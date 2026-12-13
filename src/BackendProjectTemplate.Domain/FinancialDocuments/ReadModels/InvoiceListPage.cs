namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>One keyset page of invoices. <see cref="Next"/> is the position to continue after, or null on the last page.</summary>
public sealed record InvoiceListPage(IReadOnlyList<InvoiceListItemReadModel> Items, FinancialDocumentListPosition? Next);
