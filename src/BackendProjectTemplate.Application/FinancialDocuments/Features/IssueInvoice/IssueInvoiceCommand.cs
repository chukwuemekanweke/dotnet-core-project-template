namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;

/// <summary>
/// Issues a draft invoice. When <paramref name="SettlementPaymentTransactionId"/> names the verified payment that
/// already settled the invoice's source, the invoice is issued and settled atomically in one transaction; only then may
/// <paramref name="DueAtUtc"/> precede the issuance instant (retrospective issuance).
/// </summary>
public sealed record IssueInvoiceCommand(
    Guid TenantId,
    Guid InvoiceId,
    DateTimeOffset? DueAtUtc = null,
    string? NumberSeries = null,
    Guid? SettlementPaymentTransactionId = null);
