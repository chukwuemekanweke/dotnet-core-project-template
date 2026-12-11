using BackendProjectTemplate.Consumer.Notifications;
using BackendProjectTemplate.Consumer.Notifications.Payloads;
using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Commands.Payments;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;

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

    protected override async Task HandleAsyncInternal(CreditWalletCommand message, CancellationToken cancellationToken)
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
            return;
        }

        var currency = await currencyRepository.GetByIdAsync(message.CurrencyId, cancellationToken)
            ?? throw new InvalidOperationException($"Currency '{message.CurrencyId}' was not found.");
        var wallet = await walletRepository.FirstOrDefaultAsync(
            new WalletByStakeholderAndCurrencySpecification(message.StakeholderId.Value, message.CurrencyId),
            cancellationToken);

        if (wallet is null)
        {
            wallet = Wallet.Create(message.StakeholderId.Value, message.TenantId, message.CurrencyId);
            wallet.Credit(message.Amount);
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
            wallet.Credit(message.Amount);
            walletRepository.Update(wallet);
        }

        var walletFundingNarrative = WalletTransactionNarratives.WalletFunding;

        await walletTransactionRepository.AddAsync(
            WalletTransaction.CreateCredit(wallet.Id, message.PaymentTransactionId, message.MerchantReference, message.Amount, message.CurrencyId, WalletTransactionCategory.WalletFunding, walletFundingNarrative.Title, walletFundingNarrative.CreateDescription()),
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
            CurrencyMinorUnits.TryFormat(message.Amount, currency.CurrencyCode, owner.Language, out var amountCredited))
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
                        await GetPaymentProviderNameAsync(message, cancellationToken)),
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
    }

    /// <summary>
    /// The display name of the provider that took the payment, or null when it cannot be resolved; the email then
    /// omits the row rather than failing. Only a payment from the command's tenant and payer is used.
    /// </summary>
    private async Task<string?> GetPaymentProviderNameAsync(CreditWalletCommand message, CancellationToken cancellationToken)
    {
        var payment = await paymentTransactionRepository.GetByIdAsync(message.PaymentTransactionId, cancellationToken);
        if (payment is null || payment.TenantId != message.TenantId || payment.StakeholderId != message.StakeholderId)
        {
            return null;
        }

        var provider = await paymentProviderRepository.GetByIdAsync(payment.PaymentProviderId, cancellationToken);
        return provider?.ProviderName;
    }
}


