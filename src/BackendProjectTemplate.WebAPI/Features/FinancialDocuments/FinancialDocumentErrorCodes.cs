namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments;

/// <summary>Published <c>code</c> values for invoice and receipt errors. Never rename or reuse a value.</summary>
public static class FinancialDocumentErrorCodes
{
    /// <summary>The invoice does not exist or is outside the caller's access; the two cases are indistinguishable.</summary>
    public const string InvoiceNotFound = "invoice_not_found";

    /// <summary>The receipt does not exist or is outside the caller's access; the two cases are indistinguishable.</summary>
    public const string ReceiptNotFound = "receipt_not_found";

    public const string ExportIdempotencyKeyInvalid = "financial_document_export_idempotency_key_invalid";
    public const string ExportIdempotencyKeyReused = "financial_document_export_idempotency_key_reused";
    public const string ExportVerifiedEmailRequired = "financial_document_export_verified_email_required";
    public const string ExportForbidden = "financial_document_export_forbidden";
}
