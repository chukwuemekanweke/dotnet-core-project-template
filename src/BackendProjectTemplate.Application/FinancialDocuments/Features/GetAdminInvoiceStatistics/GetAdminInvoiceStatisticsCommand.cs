namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoiceStatistics;

public sealed record GetAdminInvoiceStatisticsCommand(
    Guid? TenantId,
    string? CurrencyCode,
    DateTimeOffset? IssuedFromUtc,
    DateTimeOffset? IssuedToUtc);
