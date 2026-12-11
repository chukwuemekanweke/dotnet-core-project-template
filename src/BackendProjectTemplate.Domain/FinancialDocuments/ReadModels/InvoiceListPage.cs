namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

public sealed record InvoiceListPage(IReadOnlyList<InvoiceListItemReadModel> Items, int TotalCount);
