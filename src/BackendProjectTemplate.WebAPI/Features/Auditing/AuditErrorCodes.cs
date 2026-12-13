namespace BackendProjectTemplate.WebAPI.Features.Auditing;

/// <summary>Published <c>code</c> values for administrative audit errors. Never rename or reuse a value.</summary>
public static class AuditErrorCodes
{
    public const string VerifiedEmailRequired = "verified_email_required";
    public const string AuditExportForbidden = "audit_export_forbidden";
    public const string IdempotencyKeyReused = "idempotency_key_reused";
}
