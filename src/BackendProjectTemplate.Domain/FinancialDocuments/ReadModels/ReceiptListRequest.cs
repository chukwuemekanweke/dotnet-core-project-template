namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>Receipt list filters. Date ranges are half-open <c>[from, to)</c>; the paid range uses the verified payment instant.</summary>
public sealed record ReceiptListRequest(
    FinancialDocumentAccessScope Scope,
    int Page,
    int PageSize,
    ReceiptSortField SortBy = ReceiptSortField.IssuedAt,
    FinancialDocumentSortDirection SortDirection = FinancialDocumentSortDirection.Descending,
    string? Number = null,
    Guid? TenantId = null,
    Guid? BillingAccountId = null,
    Guid? StakeholderId = null,
    string? Customer = null,
    ReceiptSource? Source = null,
    string? CurrencyCode = null,
    DateTimeOffset? IssuedFromUtc = null,
    DateTimeOffset? IssuedToUtc = null,
    DateTimeOffset? PaidFromUtc = null,
    DateTimeOffset? PaidToUtc = null);
