using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Shouldly;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.UnitTests.Subscriptions.RenewSubscription;

public sealed class When_HandlingRenewSubscription_AfterCollectionDeadline_Should
{
    [Fact]
    public async Task ExhaustWithoutCreatingAnAttemptAndRequestSubscriptionExpiry()
    {
        var boundary = SubscriptionsConsumerTestContext.AllocatedAt;
        var context = new SubscriptionsConsumerTestContext(boundary.AddDays(7));
        var payer = Guid.CreateVersion7();
        var subscription = SubscriptionAggregate.CreatePending(
            context.TenantId, context.BillingAccountId, context.Plan.Id, BillingInterval.Monthly,
            true, boundary.AddMonths(-1), Guid.CreateVersion7(), payer.ToString());
        var purchase = SubscriptionPurchase.Create(
            context.TenantId, context.BillingAccountId, subscription.Id, context.Plan, BillingInterval.Monthly,
            Guid.CreateVersion7(), payer);
        var period = subscription.ActivateFromPayment(purchase, purchase.PaymentTransactionId, boundary.AddMonths(-1), purchase.Id);
        var renewal = SubscriptionRenewal.Create(subscription, period, payer, boundary, TimeSpan.FromDays(7));
        context.SubscriptionRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionAggregate>>(), Arg.Any<CancellationToken>())
            .Returns(subscription);
        context.RenewalRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionRenewal>>(), Arg.Any<CancellationToken>())
            .Returns(renewal);

        await context.CreateRenewHandler().HandleAsync(
            new RenewSubscriptionCommand(subscription.Id, period.PeriodEndUtc) { TenantId = context.TenantId },
            CancellationToken.None);

        renewal.Status.ShouldBe(SubscriptionRenewalStatus.Exhausted);
        renewal.Attempts.ShouldBeEmpty();
        await context.PaymentRepository.DidNotReceive().AddAsync(Arg.Any<BackendProjectTemplate.Domain.Payments.Entities.PaymentTransaction>(), Arg.Any<CancellationToken>());
        await context.CommandSender.Received(1).SendAsync(
            Arg.Is<ExpireSubscriptionCommand>(command => command.SubscriptionId == subscription.Id),
            Arg.Any<CancellationToken>());
        await context.CommandSender.Received(1).SendAsync(
            Arg.Is<VoidSubscriptionRenewalInvoiceCommand>(command => command.SubscriptionRenewalId == renewal.Id),
            Arg.Any<CancellationToken>());
    }
}
