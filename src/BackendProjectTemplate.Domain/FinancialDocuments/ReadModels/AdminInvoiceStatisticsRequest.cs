namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

public sealed record AdminInvoiceStatisticsRequest(
    DateTimeOffset NowUtc,
    Guid? TenantId,
    string? CurrencyCode,
    DateTimeOffset? IssuedFromUtc,
    DateTimeOffset? IssuedToUtc);
