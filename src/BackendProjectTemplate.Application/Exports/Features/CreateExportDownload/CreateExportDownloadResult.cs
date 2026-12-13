namespace BackendProjectTemplate.Application.Exports.Features.CreateExportDownload;

public sealed record CreateExportDownloadResult(CreateExportDownloadStatus Status, string? DownloadUrl);
