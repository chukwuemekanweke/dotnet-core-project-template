namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// Invoice list filters. Date ranges are half-open <c>[from, to)</c>. <see cref="NowUtc"/> is the instant display status
/// and overdue filters are evaluated at. Drafts are never returned to customers and are returned to administrators only
/// when <see cref="Status"/> is <see cref="InvoiceDisplayStatus.Draft"/>.
/// </summary>
public sealed record InvoiceListRequest(
    FinancialDocumentAccessScope Scope,
    DateTimeOffset NowUtc,
    int Page,
    int PageSize,
    InvoiceSortField SortBy = InvoiceSortField.IssuedAt,
    FinancialDocumentSortDirection SortDirection = FinancialDocumentSortDirection.Descending,
    InvoiceDisplayStatus? Status = null,
    bool? Overdue = null,
    string? Number = null,
    Guid? TenantId = null,
    Guid? BillingAccountId = null,
    Guid? StakeholderId = null,
    string? Customer = null,
    FinancialDocumentSourceType? SourceType = null,
    string? CurrencyCode = null,
    DateTimeOffset? IssuedFromUtc = null,
    DateTimeOffset? IssuedToUtc = null,
    DateTimeOffset? DueFromUtc = null,
    DateTimeOffset? DueToUtc = null,
    DateTimeOffset? PaidFromUtc = null,
    DateTimeOffset? PaidToUtc = null);
