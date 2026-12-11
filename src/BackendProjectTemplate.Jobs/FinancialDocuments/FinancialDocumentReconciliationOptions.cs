using BackendProjectTemplate.Application.FinancialDocuments.Features.ReconcileFinancialDocuments;

namespace BackendProjectTemplate.Jobs.FinancialDocuments;

/// <summary>
/// Bound from <c>Jobs:FinancialDocuments:Reconciliation</c>. There are no code defaults: every value must be supplied
/// by configuration (appsettings or an environment override), and <see cref="Validate"/> fails startup otherwise, so a
/// missing value can neither silently disable the job nor produce a zero-delay loop.
/// </summary>
public sealed class FinancialDocumentReconciliationOptions
{
    public const string SectionName = "Jobs:FinancialDocuments:Reconciliation";

    public bool? Enabled { get; set; }
    public int? BatchSize { get; set; }
    public TimeSpan? PollInterval { get; set; }

    /// <summary>How long the normal outbox workflow gets before an incomplete operation is re-requested.</summary>
    public TimeSpan? SettleDelay { get; set; }

    /// <summary>Operations older than this are not re-requested automatically; this is not a backfill mechanism.</summary>
    public TimeSpan? LookBack { get; set; }

    /// <summary>How long a re-request counts as in flight (covering broker retries) before it may be sent again.</summary>
    public TimeSpan? RecheckDelay { get; set; }

    /// <summary>Re-requests per operation before it is suppressed and left for manual recovery.</summary>
    public int? MaxRequests { get; set; }

    public void Validate()
    {
        if (Enabled is null)
        {
            throw new InvalidOperationException($"{SectionName}:Enabled is required.");
        }

        if (Enabled == false)
        {
            return;
        }

        Require(BatchSize, nameof(BatchSize));
        Require(PollInterval, nameof(PollInterval));
        Require(SettleDelay, nameof(SettleDelay));
        Require(LookBack, nameof(LookBack));
        Require(RecheckDelay, nameof(RecheckDelay));
        Require(MaxRequests, nameof(MaxRequests));

        if (BatchSize <= 0)
        {
            throw new InvalidOperationException($"{SectionName}:BatchSize must be greater than zero.");
        }

        if (PollInterval <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"{SectionName}:PollInterval must be a positive duration.");
        }

        if (LookBack <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"{SectionName}:LookBack must be a positive duration.");
        }

        if (SettleDelay < TimeSpan.Zero || SettleDelay >= LookBack)
        {
            throw new InvalidOperationException($"{SectionName}:SettleDelay must be non-negative and shorter than LookBack.");
        }

        if (RecheckDelay <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"{SectionName}:RecheckDelay must be a positive duration.");
        }

        if (MaxRequests <= 0)
        {
            throw new InvalidOperationException($"{SectionName}:MaxRequests must be greater than zero.");
        }
    }

    /// <summary>The validated values; only valid after <see cref="Validate"/> passed for an enabled job.</summary>
    public FinancialDocumentReconciliationPolicy ToPolicy() =>
        new(LookBack!.Value, SettleDelay!.Value, RecheckDelay!.Value, MaxRequests!.Value, BatchSize!.Value);

    private static void Require<T>(T? value, string name)
        where T : struct
    {
        if (value is null)
        {
            throw new InvalidOperationException($"{SectionName}:{name} is required when reconciliation is enabled.");
        }
    }
}
