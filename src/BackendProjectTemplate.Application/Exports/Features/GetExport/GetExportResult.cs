using BackendProjectTemplate.Domain.Exports;

namespace BackendProjectTemplate.Application.Exports.Features.GetExport;

public sealed record GetExportResult(
    Guid ExportId,
    ExportType ExportType,
    ExportStatus Status,
    string? FileName,
    string? ContentType,
    long? FileSizeInBytes,
    long? RecordCount,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    string? FailureCode);
