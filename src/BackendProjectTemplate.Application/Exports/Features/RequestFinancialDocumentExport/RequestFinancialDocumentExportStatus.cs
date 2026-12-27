namespace BackendProjectTemplate.Application.Exports.Features.RequestFinancialDocumentExport;

public enum RequestFinancialDocumentExportStatus
{
    Accepted = 1,
    NotFound = 2,
    RequesterUnavailable = 3,
    VerifiedEmailRequired = 4,
    IdempotencyKeyReused = 5,
    Forbidden = 6
}
