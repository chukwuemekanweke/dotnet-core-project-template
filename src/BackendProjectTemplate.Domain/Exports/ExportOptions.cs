namespace BackendProjectTemplate.Domain.Exports;

public sealed class ExportOptions
{
    public const string SectionName = "Exports";

    public int RetentionDays { get; init; } = 7;
    public int PresignedDownloadExpiryMinutes { get; init; } = 5;
    public int GenerationBatchSize { get; init; } = 1_000;
    public int ProcessingLeaseMinutes { get; init; } = 30;
    public int CleanupIntervalMinutes { get; init; } = 60;
    public long MaximumTemporaryFileSizeBytes { get; init; } = 10_737_418_240;

    public void Validate()
    {
        if (RetentionDays is < 1 or > 90 || PresignedDownloadExpiryMinutes is < 1 or > 15 ||
            GenerationBatchSize is < 100 or > 10_000 || ProcessingLeaseMinutes is < 5 or > 240 ||
            CleanupIntervalMinutes is < 5 or > 1_440 ||
            MaximumTemporaryFileSizeBytes is < 1_048_576 or > 1_099_511_627_776)
        {
            throw new InvalidOperationException("Export configuration is outside its supported bounds.");
        }
    }
}
