using BackendProjectTemplate.Application.Payments.Common;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Services;
using BackendProjectTemplate.Domain.Payments.Specifications;
using System.Diagnostics;

namespace BackendProjectTemplate.Application.Payments.Features.ReconcilePayments;

public sealed class PaymentReconciliationService(
    IRepository<PaymentTransaction> paymentTransactionRepository,
    IRepository<Currency> currencyRepository,
    IRepository<PaymentProvider> paymentProviderRepository,
    IEnumerable<IPaymentProviderService> paymentProviderServices,
    IEventPublisher eventPublisher,
    ICustomTelemetryContext customTelemetryContext,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    private static readonly ActorContext AnonymousActorContext = new(null, null, string.Empty, string.Empty);

    public async Task<ReconcilePaymentsResult> HandleAsync(
        DateTimeOffset oldestEligibleCreatedAtUtc,
        DateTimeOffset staleThresholdUtc,
        DateTimeOffset nextCheckThresholdUtc,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var transactions = await paymentTransactionRepository.ListAsync(
            new PendingPaymentReconciliationSpecification(
                oldestEligibleCreatedAtUtc,
                staleThresholdUtc,
                nextCheckThresholdUtc,
                batchSize),
            cancellationToken);
        if (transactions.Count == 0)
        {
            return new ReconcilePaymentsResult(0);
        }

        var now = timeProvider.GetUtcNow();
        var checkedPayments = new List<(PaymentTransaction Payment, string Provider, string Currency)>();
        foreach (var transaction in transactions)
        {
            var currency = await currencyRepository.GetByIdAsync(transaction.CurrencyId, cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Currency '{transaction.CurrencyId}' was not found for payment transaction '{transaction.Id}'.");
            var paymentProvider = await paymentProviderRepository.GetByIdAsync(transaction.PaymentProviderId, cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Payment provider '{transaction.PaymentProviderId}' was not found for payment transaction '{transaction.Id}'.");
            var paymentProviderService = paymentProviderServices.SingleOrDefault(service =>
                    string.Equals(service.ProviderKey, paymentProvider.ProviderKey, StringComparison.OrdinalIgnoreCase))
                ?? throw new PaymentProviderResolutionException(
                    $"No payment provider service is registered for '{paymentProvider.ProviderKey}'.");

            var started = Stopwatch.GetTimestamp();
            var outcome = "Exception";
            PaymentProviderVerificationResult verificationResult;
            try
            {
                verificationResult = await paymentProviderService.VerifyPaymentAsync(
                    new PaymentProviderVerificationRequest(
                        transaction.MerchantReference,
                        transaction.ProviderReference,
                        transaction.Amount,
                        currency.CurrencyCode,
                        transaction.PaymentIntent,
                        transaction.ProviderPayloadMetadata.ContainsKey("renewal_attempt_id")),
                    cancellationToken);
                outcome = verificationResult.VerificationStatus.ToString();
            }
            catch (OperationCanceledException)
            {
                outcome = "Cancelled";
                throw;
            }
            finally
            {
                customTelemetryContext.RecordPaymentEvent("payment.reconciliation.check", new()
                {
                    ["provider"] = paymentProvider.ProviderKey,
                    ["outcome"] = outcome,
                    ["repeat_check"] = transaction.LastStatusCheckAtUtc.HasValue.ToString()
                }, started);
            }

            switch (verificationResult.VerificationStatus)
            {
                case PaymentProviderVerificationStatus.Succeeded when transaction.PaymentStatus != Contracts.Payments.PaymentStatus.Succeeded:
                    transaction.MarkSucceeded(verificationResult.ProviderReference, verificationResult.StatusChangeReason, now);
                    await eventPublisher.PublishAsync(
                        new SuccessfulPaymentConfirmed
                        {
                            PaymentTransactionId = transaction.Id,
                            MerchantReference = transaction.MerchantReference,
                            PaymentIntent = transaction.PaymentIntent,
                            PaymentProviderId = transaction.PaymentProviderId,
                            CurrencyId = transaction.CurrencyId,
                            StakeholderId = transaction.StakeholderId,
                            TenantId = transaction.TenantId,
                            FlowId = string.Empty,
                            OccuredAt = now
                        },
                        cancellationToken);

                    customTelemetryContext.AddCustomEvent(
                        Observability.EventNames.Payments.ReconciliationConfirmed,
                        ObservabilityEventProperties.Create(
                            AnonymousActorContext,
                            transaction.StakeholderId,
                            additionalProperties: CreateReconciliationProperties(
                                paymentProvider.ProviderKey,
                                transaction.MerchantReference,
                                Contracts.Payments.PaymentStatus.Succeeded.ToString())));
                    break;
                case PaymentProviderVerificationStatus.Failed when transaction.PaymentStatus != Contracts.Payments.PaymentStatus.Failed:
                    transaction.MarkFailed(
                        verificationResult.ProviderReference,
                        verificationResult.FailureReason,
                        verificationResult.StatusChangeReason,
                        now);
                    await UnsuccessfulPaymentNotification.PublishAsync(transaction, eventPublisher, now, cancellationToken);
                    customTelemetryContext.AddCustomEvent(
                        Observability.EventNames.Payments.ReconciliationFailed,
                        ObservabilityEventProperties.Create(
                            AnonymousActorContext,
                            transaction.StakeholderId,
                            verificationResult.FailureReason,
                            CreateReconciliationProperties(
                                paymentProvider.ProviderKey,
                                transaction.MerchantReference,
                                Contracts.Payments.PaymentStatus.Failed.ToString())));
                    break;
                case PaymentProviderVerificationStatus.Expired when transaction.PaymentStatus != Contracts.Payments.PaymentStatus.Expired:
                    transaction.MarkExpired(
                        verificationResult.ProviderReference,
                        verificationResult.FailureReason,
                        verificationResult.StatusChangeReason);
                    await UnsuccessfulPaymentNotification.PublishAsync(transaction, eventPublisher, now, cancellationToken);
                    customTelemetryContext.AddCustomEvent(
                        Observability.EventNames.Payments.ReconciliationFailed,
                        ObservabilityEventProperties.Create(
                            AnonymousActorContext,
                            transaction.StakeholderId,
                            verificationResult.FailureReason,
                            CreateReconciliationProperties(
                                paymentProvider.ProviderKey,
                                transaction.MerchantReference,
                                Contracts.Payments.PaymentStatus.Expired.ToString())));
                    break;
                case PaymentProviderVerificationStatus.Underpaid:
                    await UnderpaidPaymentSettlement.ApplyAsync(
                        transaction,
                        verificationResult,
                        eventPublisher,
                        now,
                        cancellationToken);
                    await UnsuccessfulPaymentNotification.PublishAsync(transaction, eventPublisher, now, cancellationToken);
                    customTelemetryContext.AddCustomEvent(
                        Observability.EventNames.Payments.ReconciliationFailed,
                        ObservabilityEventProperties.Create(
                            AnonymousActorContext,
                            transaction.StakeholderId,
                            verificationResult.FailureReason,
                            CreateReconciliationProperties(
                                paymentProvider.ProviderKey,
                                transaction.MerchantReference,
                                Contracts.Payments.PaymentStatus.Underpaid.ToString())));
                    break;
                case PaymentProviderVerificationStatus.Processing:
                    break;
            }

            transaction.RecordStatusCheck(now);
            checkedPayments.Add((transaction, paymentProvider.ProviderKey, currency.CurrencyCode));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        foreach (var (payment, provider, currency) in checkedPayments)
        {
            if (payment.HasReachedTerminalState())
            {
                customTelemetryContext.RecordPayment(payment, provider, currency, "reconciliation");
            }
        }

        return new ReconcilePaymentsResult(transactions.Count);
    }

    private static Dictionary<string, string> CreateReconciliationProperties(
        string provider,
        string paymentReference,
        string terminalState) =>
        new()
        {
            [Observability.PropertyNames.Payments.Provider] = provider,
            [Observability.PropertyNames.Payments.PaymentReference] = paymentReference,
            [Observability.PropertyNames.Payments.TerminalState] = terminalState
        };
}
