using BackendProjectTemplate.Consumer.Payments;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Commands.Payments;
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
    private readonly PaymentProvider _provider;

    public When_NotifyingPaymentOutcomes_Should()
    {
        _context.SetCorrelationId();
        _currency = _context.CreateCurrency(Guid.CreateVersion7(), "NGN");
        _context.CurrencyRepository.GetByIdAsync(_currency.Id, Arg.Any<CancellationToken>()).Returns(_currency);
        _payer = new StakeholderReadModel(
            Guid.CreateVersion7(), Guid.CreateVersion7(), ConsumerTestData.Email(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), "Ada", "Lovelace", null, true);
        _context.StakeholderRepository.GetByStakeholderIdAsync(_payer.StakeholderId, Arg.Any<CancellationToken>()).Returns(_payer);
        _provider = PaymentProvider.Create("Paystack", "paystack", true);
        _context.PaymentProviderRepository.GetByIdAsync(_provider.Id, Arg.Any<CancellationToken>()).Returns(_provider);
    }

    [Fact]
    public async Task AnnounceAWalletTopUpOnceKeyedToThePayment()
    {
        var command = ArrangeTopUpCredit();

        await _context.CreateCreditWalletHandler().HandleAsync(command, CancellationToken.None);

        var sent = SingleNotification();
        sent.NotificationType.ShouldBe(NotificationType.WalletTopUpSucceeded);
        sent.MessageId.ShouldBe(NotificationMessageId.Derive(command.PaymentTransactionId, NotificationType.WalletTopUpSucceeded, null));
        var content = Content(sent);
        content["AmountCredited"].ShouldBe("NGN 20,000.00");
        content["PaymentProvider"].ShouldBe("Paystack");
        content.ShouldNotContainKey("NewBalance");
        content.ShouldNotContainKey("Balance");
        content.ShouldNotContainKey("ReceiptUrl");
    }

    [Fact]
    public async Task StillAnnounceATopUpWhoseProviderCannotBeResolved()
    {
        var command = ArrangeTopUpCredit();
        _context.PaymentProviderRepository.GetByIdAsync(_provider.Id, Arg.Any<CancellationToken>()).Returns((PaymentProvider?)null);

        await _context.CreateCreditWalletHandler().HandleAsync(command, CancellationToken.None);

        var content = Content(SingleNotification());
        content["PaymentProvider"].ShouldBeEmpty();
        content["AmountCredited"].ShouldBe("NGN 20,000.00");
    }

    [Fact]
    public async Task NotNameAProviderFromAPaymentInAnotherTenant()
    {
        var command = ArrangeTopUpCredit();
        var foreignPayment = PaymentTransaction.Create(
            command.MerchantReference, PaymentIntent.WalletTopUp, _provider.Id, command.Amount, _currency.Id, Guid.CreateVersion7(),
            Guid.CreateVersion7(), _payer.StakeholderId, Guid.CreateVersion7());
        _context.PaymentTransactionRepository.GetByIdAsync(command.PaymentTransactionId, Arg.Any<CancellationToken>()).Returns(foreignPayment);

        await _context.CreateCreditWalletHandler().HandleAsync(command, CancellationToken.None);

        Content(SingleNotification())["PaymentProvider"].ShouldBeEmpty();
        await _context.PaymentProviderRepository.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }

    [Fact]
    public async Task NotAnnounceARedeliveredTopUpAgain()
    {
        var command = ArrangeTopUpCredit();
        _context.WalletTransactionRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<WalletTransaction>>(), Arg.Any<CancellationToken>())
            .Returns(WalletTransaction.CreateCredit(
                Guid.CreateVersion7(), command.PaymentTransactionId, command.MerchantReference, command.Amount, command.CurrencyId,
                WalletTransactionCategory.WalletFunding, "title", "description"));

        await _context.CreateCreditWalletHandler().HandleAsync(command, CancellationToken.None);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task GiveConcurrentCreditsOfOnePaymentTheSameNotificationId()
    {
        // Two deliveries racing past the duplicate check: the unique wallet-transaction index lets only one commit
        // (discarding the other's outbox write), and both carry the same notification ID regardless.
        var command = ArrangeTopUpCredit();

        await _context.CreateCreditWalletHandler().HandleAsync(command, CancellationToken.None);
        await _context.CreateCreditWalletHandler().HandleAsync(command, CancellationToken.None);

        var ids = _context.CommandSender.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ICommandSender.SendAsync))
            .Where(call => call.GetArguments()[0] is SendNotificationCommand)
            .Select(call => ((SendNotificationCommand)call.GetArguments()[0]!).MessageId)
            .ToList();
        ids.Count.ShouldBe(2);
        ids.Distinct().ShouldHaveSingleItem();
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
    public async Task TellThePayerAPaymentFailedWithoutTheProviderReason(PaymentIntent intent, string isWalletTopUp)
    {
        var payment = ArrangePayment(intent, PaymentStatus.Failed);

        await HandleUnsuccessfulAsync(payment);

        var sent = SingleNotification();
        sent.NotificationType.ShouldBe(NotificationType.PaymentFailed);
        sent.StakeholderId.ShouldBe(_payer.StakeholderId);
        sent.MessageId.ShouldBe(NotificationMessageId.Derive(payment.Id, NotificationType.PaymentFailed, null));
        var content = Content(sent);
        content["IsWalletTopUp"].ShouldBe(isWalletTopUp);
        content["Amount"].ShouldBe("NGN 10,000.00");
        content["PaymentProvider"].ShouldBe("Paystack");
        content.ShouldNotContainKey("FailureReason");
        content.Values.ShouldAllBe(value => !value.Contains("honour", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task StillReportAFailureWhoseProviderCannotBeResolved()
    {
        var payment = ArrangePayment(PaymentIntent.WalletTopUp, PaymentStatus.Failed);
        _context.PaymentProviderRepository.GetByIdAsync(_provider.Id, Arg.Any<CancellationToken>()).Returns((PaymentProvider?)null);

        await HandleUnsuccessfulAsync(payment);

        var content = Content(SingleNotification());
        content["PaymentProvider"].ShouldBeEmpty();
        content["Amount"].ShouldBe("NGN 10,000.00");
    }

    [Theory]
    [InlineData(PaymentStatus.Expired)]
    [InlineData(PaymentStatus.Cancelled)]
    [InlineData(PaymentStatus.Underpaid)]
    public async Task StaySilentForOutcomesOtherThanAConfirmedFailure(PaymentStatus status)
    {
        var payment = ArrangePayment(PaymentIntent.WalletTopUp, status);

        await HandleUnsuccessfulAsync(payment);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    [Fact]
    public async Task StaySilentWhenThePayerBelongsToAnotherTenant()
    {
        var payment = ArrangePayment(PaymentIntent.WalletTopUp, PaymentStatus.Failed);
        _context.StakeholderRepository.GetByStakeholderIdAsync(_payer.StakeholderId, Arg.Any<CancellationToken>())
            .Returns(_payer with { TenantId = Guid.CreateVersion7() });

        await HandleUnsuccessfulAsync(payment);

        await _context.CommandSender.DidNotReceiveWithAnyArgs().SendAsync<SendNotificationCommand>(default!, default);
    }

    private CreditWalletCommand ArrangeTopUpCredit()
    {
        var command = _context.CreateCreditWalletCommand(2_000_000m, _currency.Id);
        command.StakeholderId = _payer.StakeholderId;
        command.TenantId = _payer.TenantId;
        var payment = PaymentTransaction.Create(
            command.MerchantReference, PaymentIntent.WalletTopUp, _provider.Id, command.Amount, _currency.Id, Guid.CreateVersion7(),
            Guid.CreateVersion7(), _payer.StakeholderId, _payer.TenantId);
        _context.PaymentTransactionRepository.GetByIdAsync(command.PaymentTransactionId, Arg.Any<CancellationToken>()).Returns(payment);
        return command;
    }

    private PaymentTransaction ArrangePayment(PaymentIntent intent, PaymentStatus status)
    {
        var payment = PaymentTransaction.Create(
            $"pay_{Guid.CreateVersion7():N}", intent, _provider.Id, 1_000_000m, _currency.Id, Guid.CreateVersion7(),
            Guid.CreateVersion7(), _payer.StakeholderId, _payer.TenantId);
        payment.MarkInitiated("provider-reference", null, null, "initiated");
        switch (status)
        {
            case PaymentStatus.Failed:
                payment.MarkFailed("provider-reference", "Do not honour (05)", "failed", _context.Clock.GetUtcNow());
                break;
            case PaymentStatus.Expired:
                payment.MarkExpired("provider-reference", "checkout_expired", "expired");
                break;
            case PaymentStatus.Underpaid:
                payment.MarkUnderpaid("provider-reference", 500_000m, "underpaid", _context.Clock.GetUtcNow());
                break;
            default:
                // No domain transition records a cancellation today; set the terminal status directly.
                typeof(PaymentTransaction).GetProperty(nameof(PaymentTransaction.PaymentStatus))!.SetValue(payment, status);
                break;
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
            _context.PaymentProviderRepository,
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
            .Single(call => call.GetMethodInfo().Name == nameof(ICommandSender.SendAsync) &&
                call.GetArguments()[0] is SendNotificationCommand)
            .GetArguments()[0]!;

    private static IReadOnlyDictionary<string, string> Content(SendNotificationCommand command) =>
        ((EmailNotificationContent)command.NotificationContent).Content;
}
