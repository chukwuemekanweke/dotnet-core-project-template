namespace BackendProjectTemplate.Domain.Common.Storage;

public sealed record ObjectStoragePresignedDownloadRequest(
    string ObjectKey,
    string StorageProviderKey,
    DateTimeOffset ExpiresAtUtc,
    string DownloadFileName,
    string ContentType);
