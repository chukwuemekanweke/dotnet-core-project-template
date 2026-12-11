namespace BackendProjectTemplate.Jobs.FinancialDocuments;

public sealed class FinancialDocumentReconciliationOptions
{
    public const string SectionName = "Jobs:FinancialDocuments:Reconciliation";

    public bool Enabled { get; set; } = true;
    public int BatchSize { get; set; } = 50;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>How long the normal outbox workflow gets before an incomplete operation is re-requested.</summary>
    public TimeSpan SettleDelay { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Operations older than this are not re-requested automatically; this is not a backfill mechanism.</summary>
    public TimeSpan LookBack { get; set; } = TimeSpan.FromDays(14);
}
