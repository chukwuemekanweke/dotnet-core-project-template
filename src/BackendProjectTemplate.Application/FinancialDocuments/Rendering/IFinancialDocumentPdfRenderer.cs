using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Rendering;

public interface IFinancialDocumentPdfRenderer
{
    void RenderInvoice(
        InvoiceDetailReadModel invoice,
        DateTimeOffset evaluationInstantUtc,
        Stream destination,
        CancellationToken cancellationToken);

    void RenderReceipt(
        ReceiptDetailReadModel receipt,
        Stream destination,
        CancellationToken cancellationToken);
}
