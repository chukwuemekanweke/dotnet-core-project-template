using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;

/// <summary>
/// Issues the original receipt for a verified payment. Payment, BillingAccount, purchase, currency and the invoice to
/// settle are all re-read and derived server-side; the description is derived from the payment intent. Issuer and
/// recipient snapshots must be built by a trusted server-side caller from authoritative configuration and ownership
/// records, never from arbitrary client input.
/// </summary>
public sealed record IssueReceiptCommand(
    Guid TenantId,
    Guid BillingAccountId,
    Guid PaymentTransactionId,
    DocumentPartySnapshot Issuer,
    DocumentPartySnapshot Recipient,
    ReceiptIssuancePurpose IssuancePurpose = ReceiptIssuancePurpose.OriginalVerifiedPayment,
    string? NumberSeries = null);
