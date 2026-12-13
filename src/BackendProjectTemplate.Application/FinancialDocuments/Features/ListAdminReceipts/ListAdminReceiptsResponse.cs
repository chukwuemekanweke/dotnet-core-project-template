namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminReceipts;

/// <summary>A page of documents and the cursor for the next page (same sort), or null on the last page.</summary>
public sealed record ListAdminReceiptsResponse(
    IReadOnlyList<AdminReceiptSummaryResponse> Items,
    string? NextCursor);
