namespace BackendProjectTemplate.Application.FinancialDocuments.Features.SettleInvoice;

/// <summary>
/// Settles the invoice that a verified payment's own source (its purchase or renewal) is documented by. The invoice is
/// derived from persisted records, never named by the caller, and no receipt is created or changed.
/// </summary>
public sealed record SettleInvoiceCommand(Guid TenantId, Guid BillingAccountId, Guid PaymentTransactionId);
