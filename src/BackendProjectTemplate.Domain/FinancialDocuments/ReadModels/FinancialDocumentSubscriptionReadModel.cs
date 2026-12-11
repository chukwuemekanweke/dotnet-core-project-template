using BackendProjectTemplate.Domain.Subscriptions;

namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// The subscription operation a document belongs to. Plan code, interval and period come from the purchase, renewal or
/// period snapshots; the plan name is the plan's current display name and is a reference only.
/// </summary>
public sealed record FinancialDocumentSubscriptionReadModel(
    Guid SubscriptionId,
    Guid? SubscriptionPurchaseId,
    Guid? SubscriptionRenewalId,
    string? PlanCode,
    string? PlanName,
    BillingInterval? BillingInterval,
    DateTimeOffset? PeriodStartUtc,
    DateTimeOffset? PeriodEndUtc);
