namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>
/// The subscription operation a document belongs to. Plan code and name come from immutable historical snapshots;
/// legacy rows return null when a reliable historical value is unavailable.
/// </summary>
public sealed record FinancialDocumentSubscriptionResponse(
    Guid SubscriptionId,
    Guid? SubscriptionPurchaseId,
    Guid? SubscriptionRenewalId,
    string? PlanCode,
    string? PlanName,
    string? BillingInterval,
    DateTimeOffset? PeriodStartUtc,
    DateTimeOffset? PeriodEndUtc);
