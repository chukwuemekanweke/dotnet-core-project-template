using BackendProjectTemplate.Domain.Exports;

namespace BackendProjectTemplate.WebAPI.Features.Exports;

public sealed record ExportResponse(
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
