namespace BackendProjectTemplate.Domain.Exports;

public sealed class ExportOptions
{
    public const string SectionName = "Exports";

    public int RetentionDays { get; init; }
    public int RequestExpirationMinutes { get; init; }
    public int PresignedDownloadExpiryMinutes { get; init; }
    public int GenerationBatchSize { get; init; }
    public int ProcessingTimeoutMinutes { get; init; }
    public int ProcessingLeaseMinutes { get; init; }
    public int CleanupIntervalMinutes { get; init; }
    public long MaximumTemporaryFileSizeBytes { get; init; }

    public void Validate()
    {
        if (RetentionDays is < 1 or > 90 || RequestExpirationMinutes is < 5 or > 1_440 ||
            PresignedDownloadExpiryMinutes is < 1 or > 15 || GenerationBatchSize is < 100 or > 10_000 ||
            ProcessingTimeoutMinutes is < 1 or > 60 || ProcessingLeaseMinutes is < 5 or > 240 ||
            ProcessingTimeoutMinutes >= ProcessingLeaseMinutes ||
            CleanupIntervalMinutes is < 5 or > 1_440 ||
            MaximumTemporaryFileSizeBytes is < 1_048_576 or > 1_073_741_824)
        {
            throw new InvalidOperationException("Export configuration is outside its supported bounds.");
        }
    }
}
