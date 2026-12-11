namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListReceipts;

public sealed record ListReceiptsResponse(
    IReadOnlyList<ReceiptSummaryResponse> Items,
    int Page,
    int PageSize,
    int TotalCount);
