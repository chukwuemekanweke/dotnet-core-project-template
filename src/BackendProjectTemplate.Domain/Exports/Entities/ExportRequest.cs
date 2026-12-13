using BackendProjectTemplate.Domain.Common.Entities;
namespace BackendProjectTemplate.Domain.Exports.Entities;

public sealed class ExportRequest : Entity, IAggregateRoot
{
    public const int MaxFileNameLength = 240;
    public const int MaxContentTypeLength = 100;
    public const int MaxObjectKeyLength = 1024;
    public const int MaxProviderKeyLength = 100;
    public const int MaxEmailLength = 320;
    public const int MaxFailureCodeLength = 100;

    private ExportRequest()
    {
    }

    private ExportRequest(
        ExportType exportType,
        Guid requestedByUserId,
        Guid requestedByStakeholderId,
        Guid? actorTenantId,
        Guid idempotencyKey,
        string recipientEmail,
        string parametersJson,
        DateTimeOffset requestedAtUtc,
        DateTimeOffset requestExpiresAtUtc)
    {
        ExportType = exportType;
        Status = ExportStatus.Pending;
        RequestedByUserId = requestedByUserId;
        RequestedByStakeholderId = requestedByStakeholderId;
        ActorTenantId = actorTenantId;
        IdempotencyKey = idempotencyKey != Guid.Empty ? idempotencyKey : throw new ArgumentException("A valid idempotency key is required.", nameof(idempotencyKey));
        RecipientEmail = NormalizeRequired(recipientEmail, nameof(recipientEmail), MaxEmailLength);
        ParametersJson = NormalizeRequired(parametersJson, nameof(parametersJson), int.MaxValue);
        RequestedAtUtc = requestedAtUtc;
        RequestExpiresAtUtc = requestExpiresAtUtc;
    }

    public ExportType ExportType { get; private set; }
    public ExportStatus Status { get; private set; }
    public Guid RequestedByUserId { get; private set; }
    public Guid RequestedByStakeholderId { get; private set; }
    public Guid? ActorTenantId { get; private set; }
    public Guid IdempotencyKey { get; private set; }
    public string RecipientEmail { get; private set; } = string.Empty;
    public string ParametersJson { get; private set; } = string.Empty;
    public string? ObjectKey { get; private set; }
    public string? StorageProviderKey { get; private set; }
    public string? FileName { get; private set; }
    public string? ContentType { get; private set; }
    public long? FileSizeInBytes { get; private set; }
    public long? RecordCount { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }
    public DateTimeOffset? ProcessingStartedAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? FailedAtUtc { get; private set; }
    public DateTimeOffset RequestExpiresAtUtc { get; private set; }
    public DateTimeOffset? ExpiresAtUtc { get; private set; }
    public int AttemptCount { get; private set; }
    public string? FailureCode { get; private set; }
    public Guid? ProcessingToken { get; private set; }
    public DateTimeOffset? ProcessingLeaseExpiresAtUtc { get; private set; }

    public static ExportRequest Create(
        ExportType exportType,
        Guid requestedByUserId,
        Guid requestedByStakeholderId,
        Guid? actorTenantId,
        Guid idempotencyKey,
        string recipientEmail,
        string parametersJson,
        DateTimeOffset requestedAtUtc,
        DateTimeOffset requestExpiresAtUtc)
    {
        if (requestedByUserId == Guid.Empty || requestedByStakeholderId == Guid.Empty)
        {
            throw new ArgumentException("A valid requester identity is required.");
        }

        if (requestExpiresAtUtc <= requestedAtUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(requestExpiresAtUtc));
        }

        return new ExportRequest(
            exportType,
            requestedByUserId,
            requestedByStakeholderId,
            actorTenantId,
            idempotencyKey,
            recipientEmail,
            parametersJson,
            requestedAtUtc,
            requestExpiresAtUtc);
    }

    public Guid Claim(DateTimeOffset utcNow, TimeSpan leaseDuration)
    {
        if (Status == ExportStatus.Completed || Status == ExportStatus.Expired || Status == ExportStatus.Failed)
        {
            throw new InvalidOperationException($"A {Status} export cannot be claimed.");
        }

        if (Status == ExportStatus.Processing && ProcessingLeaseExpiresAtUtc > utcNow)
        {
            throw new InvalidOperationException("The export is already being processed.");
        }

        if (utcNow >= RequestExpiresAtUtc)
        {
            throw new InvalidOperationException("An expired export request cannot be claimed.");
        }

        Status = ExportStatus.Processing;
        ProcessingStartedAtUtc = utcNow;
        ProcessingLeaseExpiresAtUtc = utcNow.Add(leaseDuration);
        ProcessingToken = Guid.CreateVersion7();
        AttemptCount++;
        FailureCode = null;
        return ProcessingToken.Value;
    }

    public void ReleaseForRetry(Guid processingToken, string failureCode)
    {
        EnsureCurrentWorker(processingToken);
        Status = ExportStatus.Pending;
        FailureCode = NormalizeOptional(failureCode, MaxFailureCodeLength);
        ProcessingToken = null;
        ProcessingLeaseExpiresAtUtc = null;
    }

    public void RecoverStaleProcessing(DateTimeOffset utcNow)
    {
        if (Status != ExportStatus.Processing || ProcessingLeaseExpiresAtUtc > utcNow)
        {
            throw new InvalidOperationException("The export does not have a stale processing lease.");
        }

        Status = ExportStatus.Pending;
        FailureCode = "stale_processing_recovered";
        ProcessingToken = null;
        ProcessingLeaseExpiresAtUtc = null;
    }

    public void Complete(
        Guid processingToken,
        string objectKey,
        string storageProviderKey,
        string fileName,
        string contentType,
        long fileSizeInBytes,
        long recordCount,
        DateTimeOffset completedAtUtc,
        DateTimeOffset expiresAtUtc)
    {
        EnsureCurrentWorker(processingToken);
        ObjectKey = NormalizeRequired(objectKey, nameof(objectKey), MaxObjectKeyLength);
        StorageProviderKey = NormalizeRequired(storageProviderKey, nameof(storageProviderKey), MaxProviderKeyLength);
        FileName = NormalizeRequired(fileName, nameof(fileName), MaxFileNameLength);
        ContentType = NormalizeRequired(contentType, nameof(contentType), MaxContentTypeLength);
        FileSizeInBytes = fileSizeInBytes >= 0 ? fileSizeInBytes : throw new ArgumentOutOfRangeException(nameof(fileSizeInBytes));
        RecordCount = recordCount >= 0 ? recordCount : throw new ArgumentOutOfRangeException(nameof(recordCount));
        if (expiresAtUtc <= completedAtUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAtUtc));
        }

        CompletedAtUtc = completedAtUtc;
        ExpiresAtUtc = expiresAtUtc;
        Status = ExportStatus.Completed;
        ProcessingToken = null;
        ProcessingLeaseExpiresAtUtc = null;
        FailureCode = null;
    }

    public void Fail(Guid processingToken, string failureCode, DateTimeOffset failedAtUtc)
    {
        EnsureCurrentWorker(processingToken);
        Status = ExportStatus.Failed;
        FailureCode = NormalizeRequired(failureCode, nameof(failureCode), MaxFailureCodeLength);
        FailedAtUtc = failedAtUtc;
        ProcessingToken = null;
        ProcessingLeaseExpiresAtUtc = null;
    }

    public void MarkExpired(DateTimeOffset utcNow)
    {
        var expiration = Status == ExportStatus.Completed ? ExpiresAtUtc : RequestExpiresAtUtc;
        if (Status == ExportStatus.Expired || expiration is null || utcNow < expiration)
        {
            throw new InvalidOperationException("The export has not reached its applicable expiration time.");
        }

        Status = ExportStatus.Expired;
        ProcessingToken = null;
        ProcessingLeaseExpiresAtUtc = null;
    }

    public bool IsExpired(DateTimeOffset utcNow) =>
        Status == ExportStatus.Expired ||
        (Status == ExportStatus.Completed
            ? ExpiresAtUtc is { } expiresAtUtc && utcNow >= expiresAtUtc
            : utcNow >= RequestExpiresAtUtc);

    private void EnsureCurrentWorker(Guid processingToken)
    {
        if (Status != ExportStatus.Processing || ProcessingToken != processingToken)
        {
            throw new InvalidOperationException("The export processing lease is no longer owned by this worker.");
        }
    }

    private static string NormalizeRequired(string value, string argumentName, int maxLength)
    {
        var normalized = value.Trim();
        if (normalized.Length == 0 || normalized.Length > maxLength)
        {
            throw new ArgumentException($"{argumentName} is required and must not exceed {maxLength} characters.", argumentName);
        }

        return normalized;
    }

    private static string? NormalizeOptional(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, maxLength)];
}
