using BackendProjectTemplate.Application.Common.Pagination;
namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminReceipts;

/// <summary>
/// Administrative receipt search. Date ranges are half-open <c>[from, to)</c> in UTC; the paid range filters the
/// verified payment instant. <c>Number</c> and <c>Customer</c> are case-insensitive "contains" matches.
/// </summary>
public sealed record ListAdminReceiptsRequest(
    string? Number = null,
    Guid? TenantId = null,
    Guid? BillingAccountId = null,
    Guid? StakeholderId = null,
    string? Customer = null,
    string? Source = null,
    string? CurrencyCode = null,
    DateTimeOffset? IssuedFromUtc = null,
    DateTimeOffset? IssuedToUtc = null,
    DateTimeOffset? PaidFromUtc = null,
    DateTimeOffset? PaidToUtc = null,
    string? SortBy = null,
    string? SortDirection = null,
    string? Cursor = null,
    int Limit = CursorPagination.DefaultLimit);
