namespace BackendProjectTemplate.Application.Exports.Features.CreateExportDownload;

public enum CreateExportDownloadStatus
{
    Created = 1,
    NotFound = 2,
    NotReady = 3,
    Expired = 4,
    IdentityChanged = 5,
    Forbidden = 6
}
