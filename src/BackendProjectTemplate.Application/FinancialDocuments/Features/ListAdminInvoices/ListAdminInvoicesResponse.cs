namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminInvoices;

/// <summary>A page of documents and the cursor for the next page (same sort), or null on the last page.</summary>
public sealed record ListAdminInvoicesResponse(
    IReadOnlyList<AdminInvoiceSummaryResponse> Items,
    string? NextCursor);
