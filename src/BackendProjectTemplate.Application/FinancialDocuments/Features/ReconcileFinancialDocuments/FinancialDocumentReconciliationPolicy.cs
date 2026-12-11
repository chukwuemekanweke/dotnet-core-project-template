namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ReconcileFinancialDocuments;

/// <param name="LookBack">Operations older than this are not re-requested automatically; this is not a backfill.</param>
/// <param name="SettleDelay">How long the normal outbox workflow gets before an incomplete operation is re-requested.</param>
/// <param name="RecheckDelay">How long a re-request is treated as still in flight before it may be sent again.</param>
/// <param name="MaxRequests">Re-requests per operation before it is suppressed and left for manual recovery.</param>
/// <param name="BatchSize">The most operations re-requested per kind of work in one pass.</param>
public sealed record FinancialDocumentReconciliationPolicy(
    TimeSpan LookBack,
    TimeSpan SettleDelay,
    TimeSpan RecheckDelay,
    int MaxRequests,
    int BatchSize);
