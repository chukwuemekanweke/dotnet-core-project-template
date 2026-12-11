namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

public sealed record ReceiptListPage(IReadOnlyList<ReceiptListItemReadModel> Items, int TotalCount);
