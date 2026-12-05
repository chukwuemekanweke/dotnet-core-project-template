namespace BackendProjectTemplate.Domain.Subscriptions.ReadModels;

/// <summary>
/// One page of the subscriptions behind <paramref name="Metric"/>, newest first by creation
/// (<c>CreatedAtUtc</c>, then id, descending). <paramref name="Status"/> is required for
/// <see cref="SubscriptionAnalyticsMetric.Status"/> and ignored otherwise.
/// </summary>
public sealed record SubscriptionAnalyticsSubscriptionListRequest(
    SubscriptionAnalyticsFilter Filter,
    SubscriptionAnalyticsMetric Metric,
    SubscriptionStatus? Status,
    DateTimeOffset? CursorCreatedAtUtc,
    Guid? CursorSubscriptionId,
    int Limit);
