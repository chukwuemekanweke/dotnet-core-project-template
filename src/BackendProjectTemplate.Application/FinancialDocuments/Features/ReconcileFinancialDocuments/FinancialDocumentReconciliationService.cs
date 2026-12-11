using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ReconcileFinancialDocuments;

/// <summary>
/// Re-requests incomplete automatic documents (interrupted processing, exhausted message retries, or configuration
/// that was missing and has since been corrected) through the same idempotent outbox commands the workflows use. Only
/// operations inside a bounded look-back window and at or after the activation boundary are considered, so this never
/// backfills historical operations.
/// </summary>
public sealed class FinancialDocumentReconciliationService(
    IFinancialDocumentReconciliationReadModelRepository readModelRepository,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    IOptions<FinancialDocumentIssuanceOptions> projectOptions,
    TimeProvider timeProvider,
    ILogger<FinancialDocumentReconciliationService> logger)
{
    public const string ExtinguishedRenewalVoidReason = "The renewal obligation was extinguished without payment.";

    public async Task<FinancialDocumentReconciliationResult> HandleAsync(
        TimeSpan lookBack,
        TimeSpan settleDelay,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var from = now - lookBack;
        var to = now - settleDelay;
        var options = projectOptions.Value;
        var boundary = new FinancialDocumentActivationBoundary(options.Enabled ? options.AutomaticIssuanceStartsAtUtc : null);

        var payments = await readModelRepository.ListPaymentsAwaitingDocumentsAsync(boundary, from, to, batchSize, cancellationToken);
        var renewals = await readModelRepository.ListRenewalsAwaitingInvoicesAsync(boundary, from, to, now, batchSize, cancellationToken);
        var voids = await readModelRepository.ListRenewalsAwaitingVoidAsync(batchSize, cancellationToken);

        foreach (var payment in payments)
        {
            await commandSender.SendAsync(
                new GenerateFinancialDocumentsForPaymentCommand(payment.SourceId) { TenantId = payment.TenantId },
                cancellationToken);
        }

        foreach (var renewal in renewals)
        {
            await commandSender.SendAsync(
                new IssueSubscriptionRenewalInvoiceCommand(renewal.SourceId) { TenantId = renewal.TenantId },
                cancellationToken);
        }

        foreach (var renewal in voids)
        {
            await commandSender.SendAsync(
                new VoidSubscriptionRenewalInvoiceCommand(renewal.SourceId, ExtinguishedRenewalVoidReason) { TenantId = renewal.TenantId },
                cancellationToken);
        }

        var result = new FinancialDocumentReconciliationResult(payments.Count, renewals.Count, voids.Count);
        if (result.Total > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "Financial-document reconciliation re-requested {PaymentCount} payments, {RenewalInvoiceCount} renewal invoices and {RenewalVoidCount} renewal voids.",
                result.Payments,
                result.RenewalInvoices,
                result.RenewalVoids);
        }

        return result;
    }
}
