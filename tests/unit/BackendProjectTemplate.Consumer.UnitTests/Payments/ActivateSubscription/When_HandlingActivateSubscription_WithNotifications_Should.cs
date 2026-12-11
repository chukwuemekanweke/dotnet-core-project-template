using BackendProjectTemplate.Consumer.Subscriptions;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Payments.ActivateSubscription;

public sealed class When_HandlingActivateSubscription_WithNotifications_Should
{
    private const decimal PriceInMinorUnits = 1_500_000m;

    private readonly PaymentsConsumerTestContext _context = new();
    private readonly Guid _currencyId = Guid.CreateVersion7();
    private readonly IRepository<RecurringPaymentAuthorization> _authorizationRepository = Substitute.For<IRepository<RecurringPaymentAuthorization>>();
    private readonly IRepository<BillingAccount> _billingAccountRepository = Substitute.For<IRepository<BillingAccount>>();
    private readonly IRepository<SubscriptionPlan> _planRepository = Substitute.For<IRepository<SubscriptionPlan>>();
    private readonly IStakeholderReadModelRepository _stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();

    public When_HandlingActivateSubscription_WithNotifications_Should() => _context.SetCorrelationId();

    [Fact]
    public async Task RequestTheActivationEmailAndScheduleTheRenewalNoticeThreeDaysAheadByDefault()
    {
        var command = _context.CreateActivateSubscriptionCommand(PriceInMinorUnits, _currencyId);

        await _context.CreateActivateSubscriptionHandler().HandleAsync(command, CancellationToken.None);

        await _context.CommandSender.Received(1).SendAsync(
            Arg.Is<SendSubscriptionNotificationCommand>(sent =>
                sent.Kind == SubscriptionNotificationKinds.Activated &&
                sent.SubscriptionId == _context.SeededSubscription!.Id &&
                sent.TenantId == command.TenantId),
            Arg.Any<CancellationToken>());
        var periodEnd = _context.SeededSubscription!.CurrentPeriodEndUtc!.Value;
        await _context.CommandSender.Received(1).ScheduleSendAsync(
            Arg.Is<SendUpcomingRenewalNoticeCommand>(sent => sent.RenewsAtUtc == periodEnd && sent.TenantId == command.TenantId),
            periodEnd.AddDays(-3),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ScheduleTheRenewalNoticeAtAnOverriddenLeadTime()
    {
        _context.UpcomingRenewalNoticeOptions.LeadTime = TimeSpan.FromDays(7);
        var command = _context.CreateActivateSubscriptionCommand(PriceInMinorUnits, _currencyId);

        await _context.CreateActivateSubscriptionHandler().HandleAsync(command, CancellationToken.None);

        var periodEnd = _context.SeededSubscription!.CurrentPeriodEndUtc!.Value;
        await _context.CommandSender.Received(1).ScheduleSendAsync(
            Arg.Is<SendUpcomingRenewalNoticeCommand>(sent => sent.RenewsAtUtc == periodEnd && sent.TenantId == command.TenantId),
            periodEnd.AddDays(-7),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ScheduleNoRenewalNoticeWhenDisabled()
    {
        _context.UpcomingRenewalNoticeOptions.LeadTime = null;
        var command = _context.CreateActivateSubscriptionCommand(PriceInMinorUnits, _currencyId);

        await _context.CreateActivateSubscriptionHandler().HandleAsync(command, CancellationToken.None);

        await _context.CommandSender.DidNotReceiveWithAnyArgs()
            .ScheduleSendAsync<SendUpcomingRenewalNoticeCommand>(default!, default, default);
    }

    [Fact]
    public async Task ScheduleTheNextRenewalNoticeWhenARenewalIsFulfilled()
    {
        var command = _context.CreateActivateSubscriptionCommand(PriceInMinorUnits, _currencyId);
        var purchase = _context.SeededPurchase!;
        var subscription = _context.SeededSubscription!;
        subscription.ActivateFromPayment(purchase, Guid.CreateVersion7(), _context.Clock.GetUtcNow().AddMonths(-1), purchase.Id);
        var renewal = SubscriptionRenewal.Create(subscription, subscription.Periods.Single(), _context.Clock.GetUtcNow(), TimeSpan.FromDays(7));
        renewal.StartAttempt(Guid.CreateVersion7(), command.PaymentTransactionId, "renewal-key", _context.Clock.GetUtcNow());
        _context.SubscriptionPurchaseRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionPurchase>>(), Arg.Any<CancellationToken>())
            .Returns((SubscriptionPurchase?)null);
        _context.SubscriptionRenewalRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionRenewal>>(), Arg.Any<CancellationToken>())
            .Returns(renewal);

        await _context.CreateActivateSubscriptionHandler().HandleAsync(command, CancellationToken.None);

        var renewedPeriodEnd = subscription.CurrentPeriodEndUtc!.Value;
        renewedPeriodEnd.ShouldBeGreaterThan(renewal.TargetPeriodStartUtc);
        await _context.CommandSender.Received(1).ScheduleSendAsync(
            Arg.Is<SendUpcomingRenewalNoticeCommand>(sent => sent.RenewsAtUtc == renewedPeriodEnd && sent.TenantId == command.TenantId),
            renewedPeriodEnd.AddDays(-3),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ScheduleNoRenewalNoticeForASubscriptionThatDoesNotAutoRenew()
    {
        var command = _context.CreateActivateSubscriptionCommand(PriceInMinorUnits, _currencyId, autoRenew: false);

        await _context.CreateActivateSubscriptionHandler().HandleAsync(command, CancellationToken.None);

        await _context.CommandSender.DidNotReceiveWithAnyArgs()
            .ScheduleSendAsync<SendUpcomingRenewalNoticeCommand>(default!, default, default);
    }

    [Fact]
    public async Task QuoteTheRenewalChargeInMajorUnitsBeforeTheRenewal()
    {
        var (subscription, owner) = await ActivateAsync();
        var renewsAt = subscription.CurrentPeriodEndUtc!.Value;

        await HandleNoticeAsync(subscription.Id, renewsAt, subscription.TenantId);

        var sent = SingleNotification();
        sent.NotificationType.ShouldBe(NotificationType.UpcomingRenewal);
        sent.StakeholderId.ShouldBe(owner.StakeholderId);
        sent.DeliverBeforeUtc.ShouldBe(renewsAt);
        sent.MessageId.ShouldBe(NotificationMessageId.Derive(
            subscription.Id, NotificationType.UpcomingRenewal, $"upcoming-renewal:{renewsAt.ToUnixTimeSeconds()}"));
        var content = ((EmailNotificationContent)sent.NotificationContent).Content;
        content["RenewalAmount"].ShouldBe("NGN 15,000.00");
        content["PlanSummary"].ShouldBe("Test Monthly · monthly");
    }

    [Fact]
    public async Task StaySilentWithoutAUsablePaymentAuthorization()
    {
        var (subscription, _) = await ActivateAsync(withAuthorization: false);

        await HandleNoticeAsync(subscription.Id, subscription.CurrentPeriodEndUtc!.Value, subscription.TenantId);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task StaySilentWhenTheSubscriptionIsCancellingOrThePeriodMoved()
    {
        var (subscription, _) = await ActivateAsync();
        var renewsAt = subscription.CurrentPeriodEndUtc!.Value;

        await HandleNoticeAsync(subscription.Id, renewsAt.AddDays(1), subscription.TenantId);
        subscription.ScheduleCancellation(_context.Clock.GetUtcNow(), Guid.CreateVersion7(), "actor");
        await HandleNoticeAsync(subscription.Id, renewsAt, subscription.TenantId);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task StaySilentRatherThanGuessAnUnknownCurrencyPrecision()
    {
        var (subscription, _) = await ActivateAsync(currencyCode: "XYZ");

        await HandleNoticeAsync(subscription.Id, subscription.CurrentPeriodEndUtc!.Value, subscription.TenantId);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task StaySilentOnceTheRenewalTimeHasPassed()
    {
        var (subscription, _) = await ActivateAsync();
        var renewsAt = subscription.CurrentPeriodEndUtc!.Value;

        await HandleNoticeAsync(subscription.Id, renewsAt, subscription.TenantId, new PaymentsConsumerTestContext.FakeTimeProvider(renewsAt));

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task StaySilentAfterTheSubscriptionWasCancelledImmediately()
    {
        var (subscription, _) = await ActivateAsync();
        var renewsAt = subscription.CurrentPeriodEndUtc!.Value;
        subscription.CancelImmediately(_context.Clock.GetUtcNow(), Guid.CreateVersion7(), "actor", "requested");

        await HandleNoticeAsync(subscription.Id, renewsAt, subscription.TenantId);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task StaySilentForACommandFromAnotherTenant()
    {
        var (subscription, _) = await ActivateAsync();

        await HandleNoticeAsync(subscription.Id, subscription.CurrentPeriodEndUtc!.Value, Guid.CreateVersion7());

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    private async Task<(Domain.Subscriptions.Entities.Subscription Subscription, StakeholderReadModel Owner)> ActivateAsync(
        bool withAuthorization = true,
        string currencyCode = "NGN")
    {
        var command = _context.CreateActivateSubscriptionCommand(PriceInMinorUnits, _currencyId);
        await _context.CreateActivateSubscriptionHandler().HandleAsync(command, CancellationToken.None);
        _context.CommandSender.ClearReceivedCalls();
        var subscription = _context.SeededSubscription!;

        var owner = new StakeholderReadModel(
            command.StakeholderId!.Value, Guid.CreateVersion7(), ConsumerTestData.Email(), command.TenantId, Guid.CreateVersion7(),
            Guid.CreateVersion7(), "Ada", "Lovelace", null, true);
        _stakeholderRepository.GetByStakeholderIdAsync(owner.StakeholderId, Arg.Any<CancellationToken>()).Returns(owner);
        _billingAccountRepository.GetByIdAsync(subscription.BillingAccountId, Arg.Any<CancellationToken>())
            .Returns(BillingAccount.Create(command.TenantId, BillingAccountOwnerType.Stakeholder, owner.StakeholderId, "Ada"));
        _planRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionPlan>>(), Arg.Any<CancellationToken>())
            .Returns(SubscriptionPlan.Create("TEST_MONTHLY", "Test Monthly", PriceInMinorUnits, _currencyId, Domain.Subscriptions.BillingInterval.Monthly, true));
        _context.CurrencyRepository.GetByIdAsync(_currencyId, Arg.Any<CancellationToken>())
            .Returns(_context.CreateCurrency(_currencyId, currencyCode));
        if (withAuthorization)
        {
            _authorizationRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<RecurringPaymentAuthorization>>(), Arg.Any<CancellationToken>())
                .Returns(RecurringPaymentAuthorization.Create(
                    command.TenantId, subscription.BillingAccountId, Guid.CreateVersion7(), "customer", _currencyId,
                    command.PaymentTransactionId, _context.Clock.GetUtcNow(), _context.Clock.GetUtcNow()));
        }

        return (subscription, owner);
    }

    private Task HandleNoticeAsync(Guid subscriptionId, DateTimeOffset renewsAtUtc, Guid tenantId, TimeProvider? clock = null) =>
        new SendUpcomingRenewalNoticeHandler(
            _context.CustomTelemetryContext,
            _context.CurrentActorAccessor,
            _context.MessageContext,
            _context.SubscriptionRepository,
            _authorizationRepository,
            _context.CurrencyRepository,
            new SubscriptionNotificationRecipients(_billingAccountRepository, _planRepository, _stakeholderRepository),
            _context.CommandSender,
            _context.UnitOfWork,
            clock ?? _context.Clock,
            _context.MessageInboxRepository,
            Substitute.For<ILogger<SendUpcomingRenewalNoticeHandler>>())
            .HandleAsync(new SendUpcomingRenewalNoticeCommand(subscriptionId, renewsAtUtc) { TenantId = tenantId }, CancellationToken.None);

    private SendNotificationCommand SingleNotification() =>
        (SendNotificationCommand)_context.CommandSender.ReceivedCalls()
            .Single(call => call.GetMethodInfo().Name == nameof(ICommandSender.SendAsync))
            .GetArguments()[0]!;
}
