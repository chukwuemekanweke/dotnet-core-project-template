namespace BackendProjectTemplate.Application.Subscriptions.Analytics;

/// <summary>
/// One terminal renewal event. <paramref name="ExpectedPrice"/> is an actual currency amount in
/// <paramref name="CurrencyCode"/>. Failure fields are set only for failed (exhausted) renewals.
/// </summary>
public sealed record SubscriptionAnalyticsRenewalRecordResponse(
    Guid RenewalId,
    Guid SubscriptionId,
    Guid TenantId,
    string TenantName,
    string BillingAccountOwnerType,
    Guid? StakeholderId,
    string BillingAccountDisplayName,
    Guid PlanId,
    string PlanCode,
    string PlanName,
    decimal ExpectedPrice,
    Guid CurrencyId,
    string CurrencyCode,
    string BillingInterval,
    string Outcome,
    DateTimeOffset TargetPeriodStartUtc,
    DateTimeOffset TargetPeriodEndUtc,
    DateTimeOffset CompletedAtUtc,
    int AttemptCount,
    string? FailureCode,
    string? FailureReason,
    Guid? PaymentTransactionId,
    string? PaymentReference);
