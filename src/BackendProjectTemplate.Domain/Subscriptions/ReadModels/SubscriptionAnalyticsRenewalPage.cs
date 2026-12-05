namespace BackendProjectTemplate.Domain.Subscriptions.ReadModels;

/// <summary><paramref name="TotalCount"/> is the size of the whole population, independent of the cursor.</summary>
public sealed record SubscriptionAnalyticsRenewalPage(
    IReadOnlyList<SubscriptionAnalyticsRenewalRow> Items,
    bool HasMore,
    long TotalCount);
