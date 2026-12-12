using BackendProjectTemplate.Application.Common.Pagination;
namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Invoices;

/// <summary>
/// Customer invoice list query. <c>Status</c> is a display status (<c>Issued</c>, <c>Overdue</c>, <c>Paid</c> or
/// <c>Void</c>). Omit <c>BillingAccountOwnerType</c> to list every billing account the caller may access.
/// </summary>
public sealed record ListInvoicesRequest(
    string? BillingAccountOwnerType = null,
    string? Status = null,
    DateTimeOffset? IssuedFromUtc = null,
    DateTimeOffset? IssuedToUtc = null,
    string? Cursor = null,
    int Limit = CursorPagination.DefaultLimit);
