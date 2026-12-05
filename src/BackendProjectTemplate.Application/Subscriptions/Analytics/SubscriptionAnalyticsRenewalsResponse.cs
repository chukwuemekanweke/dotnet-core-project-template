namespace BackendProjectTemplate.Application.Subscriptions.Analytics;

/// <param name="SuccessRate">
/// Fulfilled / (Fulfilled + Exhausted) * 100, rounded to two decimals; <see langword="null"/> when no renewal
/// reached a terminal outcome in the range, so "no data" is never reported as a 0% success rate.
/// </param>
public sealed record SubscriptionAnalyticsRenewalsResponse(
    long SuccessfulRenewals,
    long FailedRenewals,
    long FailedPaymentAttempts,
    long PendingRenewals,
    long AwaitingReconciliationRenewals,
    decimal? SuccessRate);
