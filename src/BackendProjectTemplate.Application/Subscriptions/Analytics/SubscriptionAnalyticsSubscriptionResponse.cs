namespace BackendProjectTemplate.Application.Subscriptions.Analytics;

/// <summary>
/// A subscription counted by an analytics figure. Membership was decided at the reporting boundary;
/// <paramref name="Status"/>, cancellation fields and billing dates are current values.
/// </summary>
/// <param name="RecurringPrice">
/// Actual currency amount of the latest period persisted before the boundary; <see langword="null"/> when no period
/// existed then. When <paramref name="IsComplimentary"/> it is a nominal allocation price, not revenue.
/// </param>
public sealed record SubscriptionAnalyticsSubscriptionResponse(
    Guid SubscriptionId,
    Guid TenantId,
    string TenantName,
    Guid BillingAccountId,
    string BillingAccountOwnerType,
    Guid? StakeholderId,
    string BillingAccountDisplayName,
    Guid PlanId,
    string PlanCode,
    string PlanName,
    string Status,
    Guid CurrencyId,
    string CurrencyCode,
    decimal? RecurringPrice,
    string? BillingInterval,
    bool IsComplimentary,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? EntitlementStartUtc,
    DateTimeOffset? EntitlementEndUtc,
    DateTimeOffset? CurrentPeriodEndUtc,
    DateTimeOffset? NextBillingAtUtc,
    bool AutoRenew,
    bool CancelAtPeriodEnd,
    DateTimeOffset? CancellationRequestedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    DateTimeOffset? EndedAtUtc);
