namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminInvoices;

/// <summary>Amounts are grouped by currency; date filters use half-open issued-at range [from, to).</summary>
public sealed record GetAdminInvoiceStatisticsRequest(
    Guid? TenantId = null,
    string? CurrencyCode = null,
    DateTimeOffset? IssuedFromUtc = null,
    DateTimeOffset? IssuedToUtc = null);
