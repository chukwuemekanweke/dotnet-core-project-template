using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.Subscriptions.ReadModels;

/// <summary>
/// A subscription in an analytics population. Membership is historical (decided at the reporting boundary);
/// <see cref="Status"/>, cancellation and billing dates are the subscription's current values. The recurring
/// price is the latest period persisted before the boundary, so it is the price that was effective then;
/// <see cref="IsComplimentary"/> marks an administrative allocation, whose price is nominal, not revenue.
/// </summary>
public sealed record SubscriptionAnalyticsSubscriptionRow(
    Guid SubscriptionId,
    Guid TenantId,
    string TenantName,
    Guid BillingAccountId,
    BillingAccountOwnerType BillingAccountOwnerType,
    Guid? StakeholderId,
    string BillingAccountDisplayName,
    Guid PlanId,
    string PlanCode,
    string PlanName,
    SubscriptionStatus Status,
    Guid CurrencyId,
    string CurrencyCode,
    decimal? RecurringPrice,
    BillingInterval? BillingInterval,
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
