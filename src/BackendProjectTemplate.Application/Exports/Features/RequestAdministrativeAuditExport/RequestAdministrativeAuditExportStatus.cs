namespace BackendProjectTemplate.Application.Exports.Features.RequestAdministrativeAuditExport;

public enum RequestAdministrativeAuditExportStatus
{
    Accepted,
    RequesterUnavailable,
    VerifiedEmailRequired,
    IdempotencyKeyReused
}
