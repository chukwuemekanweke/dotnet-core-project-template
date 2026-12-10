using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;

public sealed record IssueReceiptCommand(
    Guid TenantId,
    Guid BillingAccountId,
    Guid PaymentTransactionId,
    DocumentPartySnapshot Issuer,
    DocumentPartySnapshot Recipient,
    string Description,
    string IssuancePurpose,
    Guid? RelatedInvoiceId = null,
    string? NumberSeries = null);
