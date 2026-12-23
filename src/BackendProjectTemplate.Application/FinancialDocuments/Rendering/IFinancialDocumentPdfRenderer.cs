using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Rendering;

public interface IFinancialDocumentPdfRenderer
{
    FinancialDocumentPdfFile RenderInvoice(InvoiceDetailReadModel invoice);

    FinancialDocumentPdfFile RenderReceipt(ReceiptDetailReadModel receipt);
}
