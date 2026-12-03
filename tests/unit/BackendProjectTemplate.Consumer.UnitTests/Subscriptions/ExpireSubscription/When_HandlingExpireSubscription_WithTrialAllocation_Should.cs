using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.UnitTests.Subscriptions.ExpireSubscription;

public sealed class When_HandlingExpireSubscription_WithTrialAllocation_Should
{
    [Theory]
    [InlineData(SubscriptionAllocationSource.Trial, 1)]
    [InlineData(SubscriptionAllocationSource.Promotion, 0)]
    public async Task RequestTheTrialExpiredEmailOnlyForTrials(SubscriptionAllocationSource source, int expectedEmails)
    {
        var start = SubscriptionsConsumerTestContext.AllocatedAt;
        var end = start.AddDays(14);
        var context = new SubscriptionsConsumerTestContext(end);
        var operationId = Guid.CreateVersion7();
        var subscription = SubscriptionAggregate.CreateAllocated(
            context.TenantId, context.BillingAccountId, context.Plan, BillingInterval.Monthly, start, end, start, operationId, context.ActorId, "Grant");
        context.SubscriptionRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionAggregate>>(), Arg.Any<CancellationToken>())
            .Returns(subscription);
        context.AllocationRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionAllocation>>(), Arg.Any<CancellationToken>())
            .Returns(SubscriptionAllocation.Create(subscription, context.Plan, source, "Grant", context.ActorId, operationId, new string('f', 64)));

        await context.CreateExpireHandler().HandleAsync(
            new ExpireSubscriptionCommand(subscription.Id, end) { TenantId = context.TenantId },
            CancellationToken.None);

        await context.CommandSender.Received(expectedEmails).SendAsync(
            Arg.Is<SendSubscriptionNotificationCommand>(sent =>
                sent.Kind == SubscriptionNotificationKinds.TrialExpired &&
                sent.SubscriptionId == subscription.Id &&
                sent.TenantId == context.TenantId),
            Arg.Any<CancellationToken>());
    }
}
