namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Receipts;

/// <summary>Customer receipt list query. Omit <c>BillingAccountOwnerType</c> to list every accessible billing account.</summary>
public sealed record ListReceiptsRequest(
    string? BillingAccountOwnerType = null,
    string? Source = null,
    DateTimeOffset? IssuedFromUtc = null,
    DateTimeOffset? IssuedToUtc = null,
    int Page = 1,
    int PageSize = 20);
