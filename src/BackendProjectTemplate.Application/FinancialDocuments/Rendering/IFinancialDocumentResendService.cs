using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Rendering;

public interface IFinancialDocumentResendService
{
    Task<FinancialDocumentResendResult> ResendInvoiceAsync(
        FinancialDocumentAccessScope scope,
        Guid invoiceId,
        Guid idempotencyKey,
        CancellationToken cancellationToken);

    Task<FinancialDocumentResendResult> ResendReceiptAsync(
        FinancialDocumentAccessScope scope,
        Guid receiptId,
        Guid idempotencyKey,
        CancellationToken cancellationToken);
}
