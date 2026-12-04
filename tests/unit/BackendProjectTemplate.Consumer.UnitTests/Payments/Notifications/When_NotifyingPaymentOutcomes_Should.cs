using BackendProjectTemplate.Consumer.Payments;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Payments.Notifications;

public sealed class When_NotifyingPaymentOutcomes_Should
{
    private readonly PaymentsConsumerTestContext _context = new();
    private readonly Currency _currency;
    private readonly StakeholderReadModel _payer;

    public When_NotifyingPaymentOutcomes_Should()
    {
        _context.SetCorrelationId();
        _currency = _context.CreateCurrency(Guid.CreateVersion7(), "NGN");
        _context.CurrencyRepository.GetByIdAsync(_currency.Id, Arg.Any<CancellationToken>()).Returns(_currency);
        _payer = new StakeholderReadModel(
            Guid.CreateVersion7(), Guid.CreateVersion7(), ConsumerTestData.Email(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), "Ada", "Lovelace", null, true);
        _context.StakeholderRepository.GetByStakeholderIdAsync(_payer.StakeholderId, Arg.Any<CancellationToken>()).Returns(_payer);
    }

    [Fact]
    public async Task AnnounceAWalletTopUpOnceKeyedToThePayment()
    {
        var command = _context.CreateCreditWalletCommand(2_000_000m, _currency.Id);
        command.StakeholderId = _payer.StakeholderId;
        command.TenantId = _payer.TenantId;

        await _context.CreateCreditWalletHandler().HandleAsync(command, CancellationToken.None);

        var sent = SingleNotification();
        sent.NotificationType.ShouldBe(NotificationType.WalletTopUpSucceeded);
        sent.MessageId.ShouldBe(NotificationMessageId.Derive(command.PaymentTransactionId, NotificationType.WalletTopUpSucceeded, null));
        var content = Content(sent);
        content["AmountCredited"].ShouldBe("NGN 20,000.00");
        content.ShouldNotContainKey("NewBalance");
    }

    [Fact]
    public async Task NotAnnounceATopUpToAStakeholderOutsideTheCommandTenant()
    {
        var command = _context.CreateCreditWalletCommand(2_000_000m, _currency.Id);
        command.StakeholderId = _payer.StakeholderId;

        await _context.CreateCreditWalletHandler().HandleAsync(command, CancellationToken.None);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Theory]
    [InlineData(PaymentIntent.WalletTopUp, "true")]
    [InlineData(PaymentIntent.Subscription, "")]
    public async Task TellThePayerAFailedPaymentDidNotCharge(PaymentIntent intent, string isWalletTopUp)
    {
        var payment = ArrangePayment(intent, failed: true);

        await HandleUnsuccessfulAsync(payment);

        var sent = SingleNotification();
        sent.NotificationType.ShouldBe(NotificationType.PaymentFailed);
        sent.StakeholderId.ShouldBe(_payer.StakeholderId);
        sent.MessageId.ShouldBe(NotificationMessageId.Derive(payment.Id, NotificationType.PaymentFailed, null));
        var content = Content(sent);
        content["IsWalletTopUp"].ShouldBe(isWalletTopUp);
        content["Amount"].ShouldBe("NGN 10,000.00");
        content.ShouldNotContainKey("FailureReason");
    }

    [Fact]
    public async Task StaySilentForAnExpiredCheckout()
    {
        var payment = ArrangePayment(PaymentIntent.WalletTopUp, failed: false);

        await HandleUnsuccessfulAsync(payment);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task StaySilentWhenThePayerBelongsToAnotherTenant()
    {
        var payment = ArrangePayment(PaymentIntent.WalletTopUp, failed: true);
        _context.StakeholderRepository.GetByStakeholderIdAsync(_payer.StakeholderId, Arg.Any<CancellationToken>())
            .Returns(_payer with { TenantId = Guid.CreateVersion7() });

        await HandleUnsuccessfulAsync(payment);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    private PaymentTransaction ArrangePayment(PaymentIntent intent, bool failed)
    {
        var payment = PaymentTransaction.Create(
            $"pay_{Guid.CreateVersion7():N}", intent, Guid.CreateVersion7(), 1_000_000m, _currency.Id, Guid.CreateVersion7(),
            Guid.CreateVersion7(), _payer.StakeholderId, _payer.TenantId);
        payment.MarkInitiated("provider-reference", null, null, "initiated");
        if (failed)
        {
            payment.MarkFailed("provider-reference", "Do not honour (05)", "failed", _context.Clock.GetUtcNow());
        }
        else
        {
            payment.MarkExpired("provider-reference", "checkout_expired", "expired");
        }

        _context.PaymentTransactionRepository.GetByIdAsync(payment.Id, Arg.Any<CancellationToken>()).Returns(payment);
        return payment;
    }

    private Task HandleUnsuccessfulAsync(PaymentTransaction payment) =>
        new UnsuccessfulPaymentConcludedHandler(
            _context.CustomTelemetryContext,
            _context.CurrentActorAccessor,
            _context.MessageContext,
            _context.PaymentTransactionRepository,
            _context.SubscriptionPurchaseRepository,
            _context.SubscriptionRepository,
            _context.SubscriptionLifecyclePersistence,
            _context.CurrencyRepository,
            _context.StakeholderRepository,
            _context.CommandSender,
            _context.UnitOfWork,
            _context.Clock,
            _context.MessageInboxRepository,
            Substitute.For<ILogger<UnsuccessfulPaymentConcludedHandler>>())
            .HandleAsync(
                new UnsuccessfulPaymentConcluded
                {
                    PaymentTransactionId = payment.Id,
                    MerchantReference = payment.MerchantReference,
                    PaymentIntent = payment.PaymentIntent,
                    PaymentStatus = payment.PaymentStatus,
                    StakeholderId = payment.StakeholderId,
                    TenantId = payment.TenantId,
                    FlowId = "flow"
                },
                CancellationToken.None);

    private SendNotificationCommand SingleNotification() =>
        (SendNotificationCommand)_context.CommandSender.ReceivedCalls()
            .Single(call => call.GetMethodInfo().Name == nameof(ICommandSender.SendAsync))
            .GetArguments()[0]!;

    private static IReadOnlyDictionary<string, string> Content(SendNotificationCommand command) =>
        ((EmailNotificationContent)command.NotificationContent).Content;
}
