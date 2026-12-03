using BackendProjectTemplate.Application.Subscriptions.Features.AdministrativelyCancelSubscriptionAtPeriodEnd;
using BackendProjectTemplate.Application.Subscriptions.Features.CancelSubscriptionImmediately;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Application.UnitTests.Subscriptions;

public sealed class When_ProducingSubscriptionNotifications_Should
{
    private readonly AdminSubscriptionTestContext _context = new();

    [Fact]
    public async Task RequestTheAllocationEmailOnlyWhenTheAllocationStartsNow()
    {
        var now = AdminSubscriptionTestContext.Now;

        await _context.CreateAllocateHandler().HandleAsync(_context.CreateAllocation(now, now.AddDays(30)), CancellationToken.None);
        await ExpectNotificationAsync(SubscriptionNotificationKinds.Allocated);

        _context.CommandSender.ClearReceivedCalls();
        await _context.CreateAllocateHandler().HandleAsync(_context.CreateAllocation(now.AddDays(5), now.AddDays(30)), CancellationToken.None);
        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendSubscriptionNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task RequestTheCancellationEmailWhenAnActiveSubscriptionIsCancelledImmediately()
    {
        var subscription = _context.CreateActiveAllocation();
        _context.ReturnSubscription(subscription);

        await _context.CreateImmediateCancellationHandler().HandleAsync(
            new CancelSubscriptionImmediatelyCommand(subscription.Id, _context.TenantId, "Fraud review", _context.Actor),
            CancellationToken.None);

        await ExpectNotificationAsync(SubscriptionNotificationKinds.Cancelled, subscription.Id);
    }

    [Fact]
    public async Task NotEmailAboutCancellingAnAllocationThatNeverStarted()
    {
        var now = AdminSubscriptionTestContext.Now;
        var scheduled = SubscriptionAggregate.CreateAllocated(
            _context.TenantId, _context.TenantBillingAccount.Id, _context.Plan, _context.Plan.Prices.Single().BillingInterval,
            now.AddDays(5), now.AddDays(30), now, Guid.CreateVersion7(), _context.AdministratorId.ToString(), "Future grant");
        _context.ReturnSubscription(scheduled);

        await _context.CreateImmediateCancellationHandler().HandleAsync(
            new CancelSubscriptionImmediatelyCommand(scheduled.Id, _context.TenantId, "Withdrawn", _context.Actor),
            CancellationToken.None);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendSubscriptionNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task RequestTheCancellationEmailOnceWhenAnAdministratorCancelsAtPeriodEnd()
    {
        var subscription = _context.CreateActiveAllocation();
        _context.ReturnSubscription(subscription);
        var command = new AdministrativelyCancelSubscriptionAtPeriodEndCommand(subscription.Id, _context.TenantId, "Contract ended", _context.Actor);

        await _context.CreatePeriodEndCancellationHandler().HandleAsync(command, CancellationToken.None);
        await _context.CreatePeriodEndCancellationHandler().HandleAsync(command, CancellationToken.None);

        await ExpectNotificationAsync(SubscriptionNotificationKinds.CancellationScheduled, subscription.Id);
    }

    private Task ExpectNotificationAsync(string kind, Guid? subscriptionId = null) =>
        _context.CommandSender.Received(1).SendAsync(
            Arg.Is<SendSubscriptionNotificationCommand>(sent =>
                sent.Kind == kind &&
                sent.TenantId == _context.TenantId &&
                (subscriptionId == null || sent.SubscriptionId == subscriptionId)),
            Arg.Any<CancellationToken>());
}
