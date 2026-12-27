using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.UnitTests.Subscriptions.RenewSubscription;

public sealed class When_HandlingRenewSubscription_WithUnresolvedAttempt_Should
{
    [Fact]
    public async Task ScheduleReconciliationFromThePersistedAttemptWithoutLoadingAnyPayment()
    {
        var now = SubscriptionsConsumerTestContext.AllocatedAt;
        var context = new SubscriptionsConsumerTestContext(now);
        var payer = Guid.CreateVersion7();
        var subscription = SubscriptionAggregate.CreatePending(
            context.TenantId, context.BillingAccountId, context.Plan.Id, BillingInterval.Monthly,
            true, now.AddMonths(-1), Guid.CreateVersion7(), payer.ToString());
        var purchase = SubscriptionPurchase.Create(
            context.TenantId, context.BillingAccountId, subscription.Id, context.Plan, BillingInterval.Monthly,
            Guid.CreateVersion7(), payer);
        var period = subscription.ActivateFromPayment(purchase, purchase.PaymentTransactionId, now.AddMonths(-1), purchase.Id);
        var renewal = SubscriptionRenewal.Create(subscription, period, payer, now, TimeSpan.FromDays(7));
        var attempt = renewal.StartAttempt(Guid.CreateVersion7(), Guid.CreateVersion7(), "persisted-attempt", now);
        context.SubscriptionRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionAggregate>>(), Arg.Any<CancellationToken>())
            .Returns(subscription);
        context.RenewalRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionRenewal>>(), Arg.Any<CancellationToken>())
            .Returns(renewal);

        await context.CreateRenewHandler().HandleAsync(
            new RenewSubscriptionCommand(subscription.Id, period.PeriodEndUtc) { TenantId = context.TenantId },
            CancellationToken.None);

        await context.CommandSender.Received(1).ScheduleSendAsync(
            Arg.Is<ReconcileSubscriptionRenewalCommand>(message =>
                message.RenewalId == renewal.Id && message.RenewalAttemptId == attempt.Id && message.StakeholderId == payer),
            Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        await context.PaymentRepository.DidNotReceive().GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
