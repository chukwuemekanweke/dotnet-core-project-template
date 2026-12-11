using BackendProjectTemplate.Domain.Subscriptions;

namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>The automatic collection state of a renewal invoice's underlying obligation.</summary>
public sealed record InvoiceCollectionReadModel(
    SubscriptionRenewalStatus RenewalStatus,
    DateTimeOffset? NextAttemptAtUtc,
    DateTimeOffset? CollectionDeadlineUtc,
    bool HasUnresolvedAttempt,
    bool HasSucceededAttempt);
