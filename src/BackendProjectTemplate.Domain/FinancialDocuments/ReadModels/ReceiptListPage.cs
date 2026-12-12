namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>One keyset page of receipts. <see cref="Next"/> is the position to continue after, or null on the last page.</summary>
public sealed record ReceiptListPage(IReadOnlyList<ReceiptListItemReadModel> Items, FinancialDocumentListPosition? Next);
