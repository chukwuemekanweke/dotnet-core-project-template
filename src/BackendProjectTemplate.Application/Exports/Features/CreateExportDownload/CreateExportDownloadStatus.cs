namespace BackendProjectTemplate.Application.Exports.Features.CreateExportDownload;

public enum CreateExportDownloadStatus
{
    Created,
    NotFound,
    NotReady,
    Expired,
    IdentityChanged,
    Forbidden
}
