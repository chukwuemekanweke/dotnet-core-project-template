namespace BackendProjectTemplate.Application.Exports.Features.RequestAdministrativeAuditExport;

public enum RequestAdministrativeAuditExportStatus
{
    Accepted = 1,
    RequesterUnavailable = 2,
    VerifiedEmailRequired = 3,
    IdempotencyKeyReused = 4
}
