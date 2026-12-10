namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// Controlled receipt issuance policy. BE-DOC-01 supports only the original receipt for a verified external
/// collection; each payment may have at most one. Resend, download and regeneration act on that existing receipt
/// and are never new issuance. Future approved financial events (for example refunds) need a new value, a
/// database check-constraint change and their own uniqueness rule.
/// </summary>
public enum ReceiptIssuancePurpose
{
    OriginalVerifiedPayment = 1
}
