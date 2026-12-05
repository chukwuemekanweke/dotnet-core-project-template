namespace BackendProjectTemplate.Application.Subscriptions.Analytics;

/// <param name="RenewalSuccessRate">
/// Fulfilled / (Fulfilled + Exhausted) * 100, rounded to two decimals; <see langword="null"/> when no renewal
/// reached a terminal outcome in the range.
/// </param>
public sealed record SubscriptionAnalyticsSummaryResponse(
    DateOnly From,
    DateOnly To,
    DateTimeOffset SnapshotAtUtc,
    long ActiveSubscriptions,
    long NewSubscriptions,
    long ChurnedSubscriptions,
    long PastDueSubscriptions,
    long CancelAtPeriodEndSubscriptions,
    long SuccessfulRenewals,
    long FailedRenewals,
    decimal? RenewalSuccessRate,
    IReadOnlyList<SubscriptionAnalyticsRevenueResponse> Revenues);
