using BackendProjectTemplate.Consumer.Subscriptions;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using Shouldly;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.UnitTests.Subscriptions.Notifications;

public sealed class When_SendingSubscriptionNotifications_Should
{
    private readonly SubscriptionsConsumerTestContext _context = new(SubscriptionsConsumerTestContext.AllocatedAt.AddDays(1));
    private readonly IRepository<BillingAccount> _billingAccountRepository = Substitute.For<IRepository<BillingAccount>>();
    private readonly IRepository<SubscriptionPlan> _planRepository = Substitute.For<IRepository<SubscriptionPlan>>();
    private readonly IStakeholderReadModelRepository _stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
    private readonly StakeholderReadModel _owner;

    public When_SendingSubscriptionNotifications_Should()
    {
        _owner = new StakeholderReadModel(
            Guid.CreateVersion7(), Guid.CreateVersion7(), ConsumerTestData.Email(), _context.TenantId, Guid.CreateVersion7(),
            Guid.CreateVersion7(), "Ada", "Lovelace", null, true);
        _stakeholderRepository.GetByStakeholderIdAsync(_owner.StakeholderId, Arg.Any<CancellationToken>()).Returns(_owner);
        _billingAccountRepository.GetByIdAsync(_context.BillingAccountId, Arg.Any<CancellationToken>())
            .Returns(BillingAccount.Create(_context.TenantId, BillingAccountOwnerType.Stakeholder, _owner.StakeholderId, "Ada"));
        _planRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionPlan>>(), Arg.Any<CancellationToken>())
            .Returns(_context.Plan);
    }

    [Fact]
    public async Task SendTrialWordingForATrialAllocationKeyedToTheSubscription()
    {
        var subscription = ArrangeActiveAllocation(SubscriptionAllocationSource.Trial);

        await HandleAsync(subscription, SubscriptionNotificationKinds.Allocated);

        var sent = SingleNotification();
        sent.NotificationType.ShouldBe(NotificationType.SubscriptionAllocated);
        sent.StakeholderId.ShouldBe(_owner.StakeholderId);
        sent.MessageId.ShouldBe(NotificationMessageId.Derive(subscription.Id, NotificationType.SubscriptionAllocated, SubscriptionNotificationKinds.Allocated));
        var content = Content(sent);
        content["IsTrial"].ShouldBe("true");
        content["PlanName"].ShouldBe("Allocated");
        content.ShouldNotContainKey("AllocatedBy");
    }

    [Fact]
    public async Task QuoteTheAccessEndDateForACancellationAtPeriodEnd()
    {
        var subscription = ArrangeActiveAllocation(SubscriptionAllocationSource.Promotion);
        subscription.ScheduleCancellation(_context.Clock.GetUtcNow(), Guid.CreateVersion7(), _context.ActorId);

        await HandleAsync(subscription, SubscriptionNotificationKinds.CancellationScheduled);

        var sent = SingleNotification();
        sent.NotificationType.ShouldBe(NotificationType.SubscriptionCancelled);
        Content(sent)["AccessEndsAt"].ShouldNotBeEmpty();
    }

    [Fact]
    public async Task OmitTheAccessEndDateForAnImmediateCancellation()
    {
        var subscription = ArrangeActiveAllocation(SubscriptionAllocationSource.Promotion);
        subscription.CancelImmediately(_context.Clock.GetUtcNow(), Guid.CreateVersion7(), _context.ActorId, "Support request");

        await HandleAsync(subscription, SubscriptionNotificationKinds.Cancelled);

        var sent = SingleNotification();
        sent.NotificationType.ShouldBe(NotificationType.SubscriptionCancelled);
        Content(sent)["AccessEndsAt"].ShouldBeEmpty();
    }

    [Fact]
    public async Task StaySilentWhenAScheduledCancellationWasOvertakenByAnImmediateOne()
    {
        var subscription = ArrangeActiveAllocation(SubscriptionAllocationSource.Promotion);
        subscription.ScheduleCancellation(_context.Clock.GetUtcNow(), Guid.CreateVersion7(), _context.ActorId);
        subscription.CancelImmediately(_context.Clock.GetUtcNow(), Guid.CreateVersion7(), _context.ActorId, "Support request");

        await HandleAsync(subscription, SubscriptionNotificationKinds.CancellationScheduled);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task SendTrialExpiredOnlyForAnEndedTrial()
    {
        var trial = ArrangeActiveAllocation(SubscriptionAllocationSource.Trial);
        trial.End(trial.CurrentPeriodEndUtc!.Value, Guid.CreateVersion7());

        await HandleAsync(trial, SubscriptionNotificationKinds.TrialExpired);

        SingleNotification().NotificationType.ShouldBe(NotificationType.TrialExpired);

        _context.CommandSender.ClearReceivedCalls();
        var promotion = ArrangeActiveAllocation(SubscriptionAllocationSource.Promotion);
        promotion.End(promotion.CurrentPeriodEndUtc!.Value, Guid.CreateVersion7());

        await HandleAsync(promotion, SubscriptionNotificationKinds.TrialExpired);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task SendNothingForATenantOwnedBillingAccount()
    {
        var subscription = ArrangeActiveAllocation(SubscriptionAllocationSource.Promotion);
        _billingAccountRepository.GetByIdAsync(_context.BillingAccountId, Arg.Any<CancellationToken>())
            .Returns(BillingAccount.Create(_context.TenantId, BillingAccountOwnerType.Tenant, null, "Organization"));

        await HandleAsync(subscription, SubscriptionNotificationKinds.Allocated);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task SendNothingWhenTheCommandTenantDoesNotOwnTheSubscription()
    {
        var subscription = ArrangeActiveAllocation(SubscriptionAllocationSource.Promotion);

        await CreateHandler().HandleAsync(
            new SendSubscriptionNotificationCommand(subscription.Id, SubscriptionNotificationKinds.Allocated) { TenantId = Guid.CreateVersion7() },
            CancellationToken.None);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task SendNothingWhenTheOwnerBelongsToAnotherTenant()
    {
        var subscription = ArrangeActiveAllocation(SubscriptionAllocationSource.Promotion);
        _stakeholderRepository.GetByStakeholderIdAsync(_owner.StakeholderId, Arg.Any<CancellationToken>())
            .Returns(_owner with { TenantId = Guid.CreateVersion7() });

        await HandleAsync(subscription, SubscriptionNotificationKinds.Allocated);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task RejectAnUnknownKindWithoutRetrying()
    {
        var subscription = ArrangeActiveAllocation(SubscriptionAllocationSource.Promotion);

        await Should.ThrowAsync<CannotProcessMessageNonTransientException>(() => HandleAsync(subscription, "renewed"));
    }

    private SubscriptionAggregate ArrangeActiveAllocation(SubscriptionAllocationSource source)
    {
        var start = SubscriptionsConsumerTestContext.AllocatedAt;
        var operationId = Guid.CreateVersion7();
        var subscription = SubscriptionAggregate.CreateAllocated(
            _context.TenantId, _context.BillingAccountId, _context.Plan, BillingInterval.Monthly, start, start.AddDays(30), start,
            operationId, _context.ActorId, "Grant");
        var allocation = SubscriptionAllocation.Create(subscription, _context.Plan, source, "Grant", _context.ActorId, operationId, new string('f', 64));
        _context.SubscriptionRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionAggregate>>(), Arg.Any<CancellationToken>())
            .Returns(subscription);
        _context.AllocationRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionAllocation>>(), Arg.Any<CancellationToken>())
            .Returns(allocation);
        subscription.Status.ShouldBe(SubscriptionStatus.Active);
        return subscription;
    }

    private Task HandleAsync(SubscriptionAggregate subscription, string kind) =>
        CreateHandler().HandleAsync(
            new SendSubscriptionNotificationCommand(subscription.Id, kind) { TenantId = _context.TenantId },
            CancellationToken.None);

    private SendSubscriptionNotificationHandler CreateHandler() => new(
        _context.Telemetry,
        _context.ActorAccessor,
        _context.MessageContext,
        _context.SubscriptionRepository,
        _context.AllocationRepository,
        new SubscriptionNotificationRecipients(_billingAccountRepository, _planRepository, _stakeholderRepository),
        _context.CommandSender,
        _context.UnitOfWork,
        _context.Clock,
        _context.InboxRepository,
        Substitute.For<ILogger<SendSubscriptionNotificationHandler>>());

    private SendNotificationCommand SingleNotification() =>
        (SendNotificationCommand)_context.CommandSender.ReceivedCalls()
            .Single(call => call.GetMethodInfo().Name == nameof(ICommandSender.SendAsync))
            .GetArguments()[0]!;

    private static IReadOnlyDictionary<string, string> Content(SendNotificationCommand command) =>
        ((EmailNotificationContent)command.NotificationContent).Content;
}
