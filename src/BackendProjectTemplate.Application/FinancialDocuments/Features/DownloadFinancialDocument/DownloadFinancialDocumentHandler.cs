using BackendProjectTemplate.Application.FinancialDocuments.Rendering;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.DownloadFinancialDocument;

public sealed class DownloadFinancialDocumentHandler(
    IFinancialDocumentReadModelRepository readModelRepository,
    IFinancialDocumentPdfRenderer renderer,
    TimeProvider timeProvider)
{
    public async Task<FinancialDocumentPdfFile?> DownloadInvoiceAsync(
        FinancialDocumentAccessScope scope,
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        var invoice = await readModelRepository.GetInvoiceAsync(scope, invoiceId, cancellationToken);
        return invoice is null ? null : renderer.RenderInvoice(invoice, timeProvider.GetUtcNow());
    }

    public async Task<FinancialDocumentPdfFile?> DownloadReceiptAsync(
        FinancialDocumentAccessScope scope,
        Guid receiptId,
        CancellationToken cancellationToken)
    {
        var receipt = await readModelRepository.GetReceiptAsync(scope, receiptId, cancellationToken);
        return receipt is null ? null : renderer.RenderReceipt(receipt);
    }
}
