namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// One reconciliation pass: operations in [<paramref name="FromUtc"/>, <paramref name="ToUtc"/>) at or after their
/// tenant's activation boundary, excluding any whose last request is newer than <paramref name="RequestableBeforeUtc"/>
/// (still in flight) or that already used <paramref name="MaxRequests"/> requests (suppressed until reset).
/// </summary>
public sealed record FinancialDocumentReconciliationQuery(
    FinancialDocumentActivationBoundary Boundary,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    DateTimeOffset NowUtc,
    DateTimeOffset RequestableBeforeUtc,
    int MaxRequests,
    int Take);
