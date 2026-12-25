using BackendProjectTemplate.Domain.Subscriptions;

namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// The subscription operation a document belongs to. Plan code, interval and period come from the purchase, renewal or
/// period snapshots. Legacy rows whose historical name cannot be established return a null plan name.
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
