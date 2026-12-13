namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListReceipts;

/// <summary>A page of documents and the cursor for the next page (same sort), or null on the last page.</summary>
public sealed record ListReceiptsResponse(
    IReadOnlyList<ReceiptSummaryResponse> Items,
    string? NextCursor);
