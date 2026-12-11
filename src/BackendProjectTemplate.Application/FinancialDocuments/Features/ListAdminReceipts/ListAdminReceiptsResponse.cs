namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminReceipts;

public sealed record ListAdminReceiptsResponse(
    IReadOnlyList<AdminReceiptSummaryResponse> Items,
    int Page,
    int PageSize,
    int TotalCount);
