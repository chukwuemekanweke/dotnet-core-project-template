namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminInvoices;

public sealed record ListAdminInvoicesResponse(
    IReadOnlyList<AdminInvoiceSummaryResponse> Items,
    int Page,
    int PageSize,
    int TotalCount);
