using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;

namespace BackendProjectTemplate.Domain.UnitTests.Subscriptions;

public sealed class When_StartingSubscriptionRenewalAttempt_AfterCollectionEnded_Should
{
    [Fact]
    public void RejectTheAttemptAtTheExactDeadline()
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var plan = SubscriptionPlan.Create(
            "MONTHLY",
            "Monthly",
            5000m,
            Guid.CreateVersion7(),
            BillingInterval.Monthly,
            true);
        var subscription = Subscription.CreatePending(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            plan.Id,
            BillingInterval.Monthly,
            true,
            now.AddMonths(-1),
            Guid.CreateVersion7(),
            null);
        var purchase = SubscriptionPurchase.Create(
            subscription.TenantId,
            subscription.BillingAccountId,
            subscription.Id,
            plan,
            BillingInterval.Monthly,
            Guid.CreateVersion7(),
            Guid.CreateVersion7());
        var period = subscription.ActivateFromPayment(purchase, purchase.PaymentTransactionId, now.AddMonths(-1), purchase.Id);
        var renewal = SubscriptionRenewal.Create(subscription, period, Guid.CreateVersion7(), now, TimeSpan.FromDays(7));

        Should.Throw<AggregateStateException>(() => renewal.StartAttempt(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "renewal-at-deadline",
            renewal.CollectionDeadlineUtc!.Value));

        renewal.Attempts.ShouldBeEmpty();
        renewal.Status.ShouldBe(SubscriptionRenewalStatus.Pending);
    }
}
