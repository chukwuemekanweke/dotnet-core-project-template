namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;

public sealed record ListInvoicesResponse(
    IReadOnlyList<InvoiceSummaryResponse> Items,
    int Page,
    int PageSize,
    int TotalCount);
