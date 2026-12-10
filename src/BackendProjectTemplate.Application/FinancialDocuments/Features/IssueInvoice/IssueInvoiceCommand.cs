namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;

public sealed record IssueInvoiceCommand(
    Guid TenantId,
    Guid InvoiceId,
    DateTimeOffset? DueAtUtc = null,
    string? NumberSeries = null);
