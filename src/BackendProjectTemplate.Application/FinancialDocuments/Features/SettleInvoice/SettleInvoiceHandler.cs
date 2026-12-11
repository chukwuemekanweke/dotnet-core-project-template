using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using Microsoft.Extensions.Logging;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.SettleInvoice;

/// <summary>
/// Records exact full settlement of an issued invoice from persisted, verified payment evidence. Works whether the
/// payment's receipt was issued before or after the invoice; an existing receipt is never touched.
/// </summary>
public sealed class SettleInvoiceHandler(
    IRepository<Invoice> invoiceRepository,
    VerifiedSettlementEvidenceLoader evidenceLoader,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<SettleInvoiceHandler> logger)
{
    public async Task<SettleInvoiceResult?> HandleAsync(SettleInvoiceCommand command, CancellationToken cancellationToken)
    {
        var evidence = await evidenceLoader.LoadAsync(
            command.TenantId,
            command.BillingAccountId,
            command.PaymentTransactionId,
            cancellationToken);
        if (evidence is null)
        {
            return null;
        }

        var invoice = await FindSettleableInvoiceAsync(evidence, cancellationToken);
        if (invoice is null)
        {
            return null;
        }

        if (invoice.IsSettledBy(evidence))
        {
            return new SettleInvoiceResult(invoice.Id, true);
        }

        try
        {
            invoice.RecordFullSettlement(evidence, timeProvider.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return new SettleInvoiceResult(invoice.Id, false);
        }
        catch (Exception exception) when (exception is FinancialDocumentConcurrencyException or InvoiceSettlementConflictException)
        {
            // Decide from committed state only: the same payment winning concurrently is a replay; anything else is a
            // genuine conflict that must not be hidden.
            unitOfWork.DiscardChanges();
            var committed = await FindSettleableInvoiceAsync(evidence, cancellationToken);
            if (committed is not null && committed.IsSettledBy(evidence))
            {
                return new SettleInvoiceResult(committed.Id, true);
            }

            logger.LogWarning(
                "Settlement of invoice {InvoiceId} by payment {PaymentTransactionId} for tenant {TenantId} lost a concurrent update.",
                invoice.Id,
                evidence.PaymentTransactionId,
                evidence.TenantId);
            throw;
        }
    }

    private async Task<Invoice?> FindSettleableInvoiceAsync(
        VerifiedSettlementEvidence evidence,
        CancellationToken cancellationToken) =>
        evidence.SubscriptionPurchaseId is { } purchaseId
            ? await invoiceRepository.FirstOrDefaultAsync(
                new SettleableInvoiceBySubscriptionPurchaseSpecification(evidence.TenantId, purchaseId),
                cancellationToken)
            : evidence.SubscriptionRenewalId is { } renewalId
                ? await invoiceRepository.FirstOrDefaultAsync(
                    new SettleableInvoiceBySubscriptionRenewalSpecification(evidence.TenantId, renewalId),
                    cancellationToken)
                : null;
}
