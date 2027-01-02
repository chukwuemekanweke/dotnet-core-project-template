using BackendProjectTemplate.Consumer.Notifications;
using BackendProjectTemplate.Consumer.Notifications.Payloads;
using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Commands.Payments;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Money;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using System.Diagnostics.CodeAnalysis;

namespace BackendProjectTemplate.Consumer.Payments;

public sealed class CreditWalletHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IRepository<Currency> currencyRepository,
    IRepository<Wallet> walletRepository,
    IRepository<WalletTransaction> walletTransactionRepository,
    IRepository<PaymentTransaction> paymentTransactionRepository,
    IRepository<PaymentProvider> paymentProviderRepository,
    IStakeholderReadModelRepository stakeholderReadModelRepository,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IRepository<MessageInbox> messageInboxRepository,
    ILogger<CreditWalletHandler> logger) : BaseMessageHandler<CreditWalletCommand>(customTelemetryContext, currentActorAccessor, messageContext, messageInboxRepository, unitOfWork, timeProvider, logger)
{
    public ICurrentActorAccessor CurrentActorAccessor { get; } = currentActorAccessor;

    protected override async Task<FulfillmentOutcome> HandleAsyncInternal(CreditWalletCommand message, CancellationToken cancellationToken)
    {
        if (!message.StakeholderId.HasValue)
        {
            throw new CannotProcessMessageNonTransientException("CreditWalletCommand must contain a valid stakeholder id.");
        }

        var existingWalletTransaction = await walletTransactionRepository.FirstOrDefaultAsync(
            new WalletTransactionByPaymentTransactionSpecification(message.PaymentTransactionId),
            cancellationToken);
        if (existingWalletTransaction is not null)
        {
            return FulfillmentOutcome.Duplicate;
        }

        var payment = await paymentTransactionRepository.GetByIdAsync(message.PaymentTransactionId, cancellationToken);
        var creditAmount = ResolveCreditAmount(payment, message);

        var currency = await currencyRepository.GetByIdAsync(message.CurrencyId, cancellationToken)
            ?? throw new InvalidOperationException($"Currency '{message.CurrencyId}' was not found.");
        var wallet = await walletRepository.FirstOrDefaultAsync(
            new WalletByStakeholderAndCurrencySpecification(message.StakeholderId.Value, message.CurrencyId),
            cancellationToken);

        if (wallet is null)
        {
            wallet = Wallet.Create(message.StakeholderId.Value, message.TenantId, message.CurrencyId);
            wallet.Credit(creditAmount);
            await walletRepository.AddAsync(wallet, cancellationToken);
            CustomTelemetryContext.AddCustomEvent(
                Observability.EventNames.Payments.WalletCreated,
                ObservabilityEventProperties.Create(
                    CurrentActorAccessor,
                    message.StakeholderId,
                    additionalProperties: new Dictionary<string, string>
                    {
                        [Observability.PropertyNames.Payments.CurrencyId] = message.CurrencyId.ToString(),
                        [Observability.PropertyNames.Payments.CurrencyCode] = currency.CurrencyCode,
                        [Observability.PropertyNames.Payments.WalletId] = wallet.Id.ToString()
                    }));
        }
        else
        {
            wallet.Credit(creditAmount);
            walletRepository.Update(wallet);
        }

        var walletFundingNarrative = WalletTransactionNarratives.WalletFunding;

        await walletTransactionRepository.AddAsync(
            WalletTransaction.CreateCredit(wallet.Id, message.PaymentTransactionId, message.MerchantReference, creditAmount, message.CurrencyId, WalletTransactionCategory.WalletFunding, walletFundingNarrative.Title, walletFundingNarrative.CreateDescription()),
            cancellationToken);

        // Document processing is independent: this outbox command is committed only with the wallet credit and
        // generates a receipt later without being able to roll the credit back.
        await commandSender.SendAsync(
            new GenerateFinancialDocumentsForPaymentCommand(message.PaymentTransactionId)
            {
                StakeholderId = message.StakeholderId,
                TenantId = message.TenantId,
                FlowId = message.FlowId
            },
            cancellationToken);

        // Written in the credit's transaction and keyed to the payment, so a top-up is announced once.
        var owner = await stakeholderReadModelRepository.GetByStakeholderIdAsync(message.StakeholderId.Value, cancellationToken);
        if (owner?.TenantId == message.TenantId &&
            CurrencyPrecision.TryFormat(creditAmount, currency.CurrencyCode, owner.Language, out var amountCredited))
        {
            await commandSender.SendAsync(
                NotificationCommandFactory.CreateEmail(
                    owner,
                    NotificationType.WalletTopUpSucceeded,
                    new WalletTopUpSucceededPayload(
                        owner.FirstName,
                        amountCredited,
                        message.MerchantReference,
                        Clock.GetUtcNow(),
                        await GetPaymentProviderNameAsync(payment, cancellationToken)),
                    message.PaymentTransactionId),
                cancellationToken);
        }

        CustomTelemetryContext.AddCustomEvent(
            Observability.EventNames.Payments.WalletCredited,
            ObservabilityEventProperties.Create(
                CurrentActorAccessor,
                message.StakeholderId,
                additionalProperties: new Dictionary<string, string>
                {
                    [Observability.PropertyNames.Payments.PaymentReference] = message.MerchantReference,
                    [Observability.PropertyNames.Payments.CurrencyId] = message.CurrencyId.ToString(),
                    [Observability.PropertyNames.Payments.CurrencyCode] = currency.CurrencyCode,
                    [Observability.PropertyNames.Payments.WalletId] = wallet.Id.ToString()
                }));
        return FulfillmentOutcome.Completed;
    }

    /// <summary>
    /// The amount to credit, taken from the persisted payment rather than the message: the full amount of a succeeded
    /// top-up or the collected amount of an underpaid one. The payment row is the single authoritative source, so a
    /// message queued before monetary amounts became actual currency values is still credited correctly.
    /// </summary>
    private static decimal ResolveCreditAmount([NotNull] PaymentTransaction? payment, CreditWalletCommand message)
    {
        if (payment is null ||
            payment.PaymentIntent != PaymentIntent.WalletTopUp ||
            payment.TenantId != message.TenantId ||
            payment.StakeholderId != message.StakeholderId ||
            payment.CurrencyId != message.CurrencyId ||
            !string.Equals(payment.MerchantReference, message.MerchantReference, StringComparison.Ordinal))
        {
            throw new CannotProcessMessageNonTransientException(
                $"CreditWalletCommand does not match wallet top-up payment '{message.PaymentTransactionId}'.");
        }

        return payment.PaymentStatus switch
        {
            PaymentStatus.Succeeded => payment.Amount,
            PaymentStatus.Underpaid when payment.AmountPaid is > 0 => payment.AmountPaid.Value,
            _ => throw new CannotProcessMessageNonTransientException(
                $"Payment '{message.PaymentTransactionId}' is not a verified collection and cannot fund a wallet.")
        };
    }

    /// <summary>
    /// The display name of the provider that took the payment, or null when it cannot be resolved; the email then
    /// omits the row rather than failing.
    /// </summary>
    private async Task<string?> GetPaymentProviderNameAsync(PaymentTransaction payment, CancellationToken cancellationToken)
    {
        var provider = await paymentProviderRepository.GetByIdAsync(payment.PaymentProviderId, cancellationToken);
        return provider?.ProviderName;
    }
}
