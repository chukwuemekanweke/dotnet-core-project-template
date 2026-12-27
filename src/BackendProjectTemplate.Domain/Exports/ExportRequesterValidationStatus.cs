namespace BackendProjectTemplate.Domain.Exports;

public enum ExportRequesterValidationStatus
{
    Valid = 1,
    RequesterUnavailable = 2,
    IdentityChanged = 3,
    AuthorizationRevoked = 4,
    UnsupportedExportType = 5,
    InvalidParameters = 6
}
