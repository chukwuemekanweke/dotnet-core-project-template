namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// No-tracking invoice and receipt reads. Access scope, filters, ordering and paging are applied in the database; a
/// document outside the scope is indistinguishable from a missing one.
/// </summary>
public interface IFinancialDocumentReadModelRepository
{
    Task<InvoiceListPage> ListInvoicesAsync(InvoiceListRequest request, CancellationToken cancellationToken);

    Task<InvoiceDetailReadModel?> GetInvoiceAsync(
        FinancialDocumentAccessScope scope,
        Guid invoiceId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<InvoiceSummaryStatisticsReadModel>> GetAdminInvoiceStatisticsAsync(
        AdminInvoiceStatisticsRequest request,
        CancellationToken cancellationToken);

    Task<ReceiptListPage> ListReceiptsAsync(ReceiptListRequest request, CancellationToken cancellationToken);

    Task<ReceiptDetailReadModel?> GetReceiptAsync(
        FinancialDocumentAccessScope scope,
        Guid receiptId,
        CancellationToken cancellationToken);
}
