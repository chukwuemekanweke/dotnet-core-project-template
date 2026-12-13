namespace BackendProjectTemplate.Domain.Common.Storage;

public sealed record ObjectStoragePresignedDownloadResult(string DownloadUrl, DateTimeOffset ExpiresAtUtc);
