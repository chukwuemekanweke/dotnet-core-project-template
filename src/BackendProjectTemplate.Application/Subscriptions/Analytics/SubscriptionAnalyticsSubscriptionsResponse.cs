namespace BackendProjectTemplate.Application.Subscriptions.Analytics;

/// <summary>
/// One page of the subscriptions behind an analytics figure for the resolved inclusive UTC range.
/// <paramref name="TotalCount"/> is the whole population and equals the matching figure for the same filters.
/// </summary>
public sealed record SubscriptionAnalyticsSubscriptionsResponse(
    DateOnly From,
    DateOnly To,
    DateTimeOffset SnapshotAtUtc,
    string Metric,
    string? Status,
    long TotalCount,
    IReadOnlyList<SubscriptionAnalyticsSubscriptionResponse> Items,
    string? NextCursor);
