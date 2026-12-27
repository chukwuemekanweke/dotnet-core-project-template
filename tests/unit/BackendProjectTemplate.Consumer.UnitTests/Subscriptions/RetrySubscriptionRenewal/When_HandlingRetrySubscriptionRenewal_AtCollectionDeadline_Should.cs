using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Subscriptions.RetrySubscriptionRenewal;

public sealed class When_HandlingRetrySubscriptionRenewal_AtCollectionDeadline_Should
{
    [Fact]
    public async Task ExhaustWithoutLoadingAuthorizationOrCreatingPayment()
    {
        var boundary = SubscriptionsConsumerTestContext.AllocatedAt;
        var context = new SubscriptionsConsumerTestContext(boundary);
        var plan = context.Plan;

        // Use a paid subscription fixture because administrative allocations deliberately never renew.
        var paid = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription.CreatePending(
            context.TenantId, context.BillingAccountId, plan.Id, BillingInterval.Monthly, true,
            boundary.AddMonths(-1), Guid.CreateVersion7(), null);
        var paidPurchase = SubscriptionPurchase.Create(
            context.TenantId, context.BillingAccountId, paid.Id, plan, BillingInterval.Monthly,
            Guid.CreateVersion7(), Guid.CreateVersion7());
        var period = paid.ActivateFromPayment(paidPurchase, paidPurchase.PaymentTransactionId, boundary.AddMonths(-1), paidPurchase.Id);
        var renewal = SubscriptionRenewal.Create(paid, period, paidPurchase.InitiatedByStakeholderId, boundary.AddDays(-7), TimeSpan.FromDays(7));
        var deadline = renewal.CollectionDeadlineUtc!.Value;
        context.Clock.UtcNow = deadline;
        var attempt = renewal.StartAttempt(Guid.CreateVersion7(), Guid.CreateVersion7(), "failed-attempt", deadline.AddDays(-1));
        attempt.MarkFailed("declined", "Declined", deadline.AddDays(-1), deadline);
        renewal.MarkRetryScheduled(deadline);
        context.RenewalRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionRenewal>>(), Arg.Any<CancellationToken>())
            .Returns(renewal);

        await context.CreateRetryHandler().HandleAsync(
            new RetrySubscriptionRenewalCommand(renewal.Id, 1) { TenantId = context.TenantId },
            CancellationToken.None);

        renewal.Status.ShouldBe(SubscriptionRenewalStatus.Exhausted);
        renewal.Attempts.Count.ShouldBe(1);
        await context.AuthorizationRepository.DidNotReceive().GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await context.PaymentRepository.DidNotReceive().AddAsync(Arg.Any<BackendProjectTemplate.Domain.Payments.Entities.PaymentTransaction>(), Arg.Any<CancellationToken>());
        await context.CommandSender.Received(1).SendAsync(
            Arg.Is<VoidSubscriptionRenewalInvoiceCommand>(command => command.SubscriptionRenewalId == renewal.Id),
            Arg.Any<CancellationToken>());
    }
}
