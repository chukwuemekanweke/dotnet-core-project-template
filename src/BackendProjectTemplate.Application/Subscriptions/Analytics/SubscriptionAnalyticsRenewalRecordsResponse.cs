namespace BackendProjectTemplate.Application.Subscriptions.Analytics;

/// <summary>
/// One page of the renewals counted as successful or failed for the resolved inclusive UTC range.
/// <paramref name="TotalCount"/> equals the matching renewal count for the same filters.
/// </summary>
public sealed record SubscriptionAnalyticsRenewalRecordsResponse(
    DateOnly From,
    DateOnly To,
    string Outcome,
    long TotalCount,
    IReadOnlyList<SubscriptionAnalyticsRenewalRecordResponse> Items,
    string? NextCursor);
