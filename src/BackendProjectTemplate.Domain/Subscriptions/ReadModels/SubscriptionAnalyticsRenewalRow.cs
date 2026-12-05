using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.Subscriptions.ReadModels;

/// <summary>
/// One renewal event (not a unique subscription). The failure fields come from the latest failed attempt and
/// are only set for exhausted renewals; the payment fields come from the latest attempt that has a payment.
/// </summary>
public sealed record SubscriptionAnalyticsRenewalRow(
    Guid RenewalId,
    Guid SubscriptionId,
    Guid TenantId,
    string TenantName,
    BillingAccountOwnerType BillingAccountOwnerType,
    Guid? StakeholderId,
    string BillingAccountDisplayName,
    Guid PlanId,
    string PlanCode,
    string PlanName,
    decimal ExpectedPrice,
    Guid CurrencyId,
    string CurrencyCode,
    BillingInterval BillingInterval,
    SubscriptionRenewalStatus Status,
    DateTimeOffset TargetPeriodStartUtc,
    DateTimeOffset TargetPeriodEndUtc,
    DateTimeOffset CompletedAtUtc,
    int AttemptCount,
    string? FailureCode,
    string? FailureReason,
    Guid? PaymentTransactionId,
    string? PaymentReference);
