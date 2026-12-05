namespace BackendProjectTemplate.Domain.Subscriptions.ReadModels;

/// <summary>
/// One page of the terminal renewals behind <paramref name="Outcome"/>, most recently completed first
/// (<c>CompletedAtUtc</c>, then id, descending).
/// </summary>
public sealed record SubscriptionAnalyticsRenewalListRequest(
    SubscriptionAnalyticsFilter Filter,
    SubscriptionAnalyticsRenewalOutcome Outcome,
    DateTimeOffset? CursorCompletedAtUtc,
    Guid? CursorRenewalId,
    int Limit);
