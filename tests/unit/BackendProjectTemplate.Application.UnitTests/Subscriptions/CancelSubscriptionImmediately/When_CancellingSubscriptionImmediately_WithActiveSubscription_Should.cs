using BackendProjectTemplate.Application.Subscriptions.Features.CancelSubscriptionImmediately;
using BackendProjectTemplate.Domain.Auditing;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.Subscriptions.CancelSubscriptionImmediately;

public sealed class When_CancellingSubscriptionImmediately_WithActiveSubscription_Should
{
    [Fact]
    public async Task EndEntitlementPersistHistoryAndCancelOpenRenewals()
    {
        var context = new AdminSubscriptionTestContext();
        var now = AdminSubscriptionTestContext.Now;
        var payer = Guid.CreateVersion7();
        var allocated = context.CreateActiveAllocation();
        var subscription = Subscription.CreatePending(
            allocated.TenantId, allocated.BillingAccountId, context.Plan.Id, allocated.BillingInterval,
            true, now.AddMonths(-1), Guid.CreateVersion7(), payer.ToString());
        var purchase = SubscriptionPurchase.Create(
            subscription.TenantId, subscription.BillingAccountId, subscription.Id, context.Plan,
            subscription.BillingInterval, Guid.CreateVersion7(), payer);
        subscription.ActivateFromPayment(purchase, purchase.PaymentTransactionId, now.AddMonths(-1), purchase.Id);
        context.ReturnSubscription(subscription);
        var openRenewal = SubscriptionRenewal.Create(
            subscription,
            subscription.Periods.Single(),
            payer,
            AdminSubscriptionTestContext.Now,
            TimeSpan.FromDays(7));
        context.RenewalRepository.ListAsync(Arg.Any<ISpecification<SubscriptionRenewal>>(), Arg.Any<CancellationToken>())
            .Returns([openRenewal]);

        var result = await context.CreateImmediateCancellationHandler().HandleAsync(
            new CancelSubscriptionImmediatelyCommand(subscription.Id, context.TenantId, "Fraud review", context.Actor),
            CancellationToken.None);

        result.Status.ShouldBe(CancelSubscriptionImmediatelyStatus.Cancelled);
        result.Subscription!.Status.ShouldBe(nameof(SubscriptionStatus.Cancelled));
        result.Subscription.EndedAtUtc.ShouldBe(AdminSubscriptionTestContext.Now);
        result.Subscription.CancellationReason.ShouldBe("Fraud review");
        openRenewal.Status.ShouldBe(SubscriptionRenewalStatus.Cancelled);
        await context.LifecyclePersistence.Received(1).AddStatusHistoryAsync(
            Arg.Is<SubscriptionStatusHistory>(history =>
                history.NewStatus == SubscriptionStatus.Cancelled &&
                history.ActorId == context.AdministratorId.ToString() &&
                history.Details == "Fraud review"),
            Arg.Any<CancellationToken>());
        await context.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await context.AuditRecorder.Received(1).RecordAsync(
            Arg.Is<AdministrativeAuditEntry>(entry =>
                entry.Action == AdministrativeAuditActions.Subscriptions.Cancelled &&
                entry.TargetId == subscription.Id &&
                entry.TargetTenantId == context.TenantId &&
                entry.Reason == "Fraud review" &&
                entry.Changes!.ToJson() == "{\"status\":{\"previous\":\"Active\",\"current\":\"Cancelled\"}}"),
            Arg.Any<CancellationToken>());
    }
}
