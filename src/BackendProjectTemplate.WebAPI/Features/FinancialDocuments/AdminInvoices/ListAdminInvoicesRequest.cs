using BackendProjectTemplate.Application.Common.Pagination;
namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminInvoices;

/// <summary>
/// Administrative invoice search. Date ranges are half-open <c>[from, to)</c> in UTC. <c>Status</c> is a display status;
/// drafts are listed only with <c>Status=Draft</c>. <c>Number</c> and <c>Customer</c> are case-insensitive "contains"
/// matches (customer matches the recipient snapshot name or email and the billing account display name).
/// </summary>
public sealed record ListAdminInvoicesRequest(
    string? Status = null,
    bool? Overdue = null,
    string? Number = null,
    Guid? TenantId = null,
    Guid? BillingAccountId = null,
    Guid? StakeholderId = null,
    string? Customer = null,
    string? SourceType = null,
    string? CurrencyCode = null,
    DateTimeOffset? IssuedFromUtc = null,
    DateTimeOffset? IssuedToUtc = null,
    DateTimeOffset? DueFromUtc = null,
    DateTimeOffset? DueToUtc = null,
    DateTimeOffset? PaidFromUtc = null,
    DateTimeOffset? PaidToUtc = null,
    string? SortBy = null,
    string? SortDirection = null,
    string? Cursor = null,
    int Limit = CursorPagination.DefaultLimit);
