using BackendProjectTemplate.Domain.Common.Entities;

namespace BackendProjectTemplate.Domain.Exports.Entities;

public sealed class ExportStorageAttempt : Entity, IAggregateRoot
{
    private ExportStorageAttempt()
    {
    }

    private ExportStorageAttempt(
        Guid exportRequestId,
        Guid processingToken,
        string objectKey,
        string storageProviderKey,
        DateTimeOffset cleanupAfterUtc)
    {
        ExportRequestId = exportRequestId;
        ProcessingToken = processingToken;
        ObjectKey = objectKey;
        StorageProviderKey = storageProviderKey;
        CleanupAfterUtc = cleanupAfterUtc;
    }

    public Guid ExportRequestId { get; private set; }
    public Guid ProcessingToken { get; private set; }
    public string ObjectKey { get; private set; } = string.Empty;
    public string StorageProviderKey { get; private set; } = string.Empty;
    public DateTimeOffset CleanupAfterUtc { get; private set; }
    public DateTimeOffset? UploadedAtUtc { get; private set; }
    public DateTimeOffset? CommittedAtUtc { get; private set; }
    public DateTimeOffset? CleanedAtUtc { get; private set; }
    public int CleanupFailureCount { get; private set; }
    public string? LastCleanupFailureCode { get; private set; }

    public static ExportStorageAttempt Create(
        Guid exportRequestId,
        Guid processingToken,
        string objectKey,
        string storageProviderKey,
        DateTimeOffset cleanupAfterUtc)
    {
        if (exportRequestId == Guid.Empty || processingToken == Guid.Empty)
        {
            throw new ArgumentException("Valid export and processing identifiers are required.");
        }

        return new(
            exportRequestId,
            processingToken,
            Normalize(objectKey, nameof(objectKey), ExportRequest.MaxObjectKeyLength),
            Normalize(storageProviderKey, nameof(storageProviderKey), ExportRequest.MaxProviderKeyLength),
            cleanupAfterUtc);
    }

    public void MarkUploaded(DateTimeOffset utcNow) => UploadedAtUtc = utcNow;

    public void MarkCommitted(DateTimeOffset utcNow)
    {
        CommittedAtUtc = utcNow;
        LastCleanupFailureCode = null;
    }

    public void MarkCleaned(DateTimeOffset utcNow)
    {
        CleanedAtUtc = utcNow;
        LastCleanupFailureCode = null;
    }

    public void RecordCleanupFailure(string failureCode)
    {
        CleanupFailureCount++;
        LastCleanupFailureCode = Normalize(failureCode, nameof(failureCode), ExportRequest.MaxFailureCodeLength);
    }

    private static string Normalize(string value, string argumentName, int maxLength)
    {
        var normalized = value.Trim();
        return normalized.Length is > 0 && normalized.Length <= maxLength
            ? normalized
            : throw new ArgumentException($"{argumentName} is required and must not exceed {maxLength} characters.", argumentName);
    }
}
