namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>
/// The subscription operation a document belongs to. <c>PlanName</c> is the plan's current display name (a reference,
/// not part of the document); the document's own lines carry the historical description.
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
