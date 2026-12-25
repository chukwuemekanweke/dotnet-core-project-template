namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments;

/// <summary>Published <c>code</c> values for invoice and receipt errors. Never rename or reuse a value.</summary>
public static class FinancialDocumentErrorCodes
{
    /// <summary>The invoice does not exist or is outside the caller's access; the two cases are indistinguishable.</summary>
    public const string InvoiceNotFound = "invoice_not_found";

    /// <summary>The receipt does not exist or is outside the caller's access; the two cases are indistinguishable.</summary>
    public const string ReceiptNotFound = "receipt_not_found";

    /// <summary>The resend request omitted a valid non-empty UUID idempotency key.</summary>
    public const string ResendIdempotencyKeyInvalid = "financial_document_resend_idempotency_key_invalid";

    /// <summary>The immutable document snapshot has no deliverable recipient information.</summary>
    public const string ResendRecipientUnavailable = "financial_document_resend_recipient_unavailable";
}
