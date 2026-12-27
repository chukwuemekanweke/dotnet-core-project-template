namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// One reconciliation pass: operations in [<paramref name="FromUtc"/>, <paramref name="ToUtc"/>) that are eligible
/// under their tenant override or the always-enabled project fallback, excluding any whose last request is newer than
/// <paramref name="RequestableBeforeUtc"/> (still in flight) or that already used <paramref name="MaxRequests"/>
/// requests (suppressed until reset).
/// </summary>
public sealed record FinancialDocumentReconciliationQuery(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    DateTimeOffset NowUtc,
    DateTimeOffset RequestableBeforeUtc,
    int MaxRequests,
    int Take);
