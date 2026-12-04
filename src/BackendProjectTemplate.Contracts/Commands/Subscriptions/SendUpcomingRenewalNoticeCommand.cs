namespace BackendProjectTemplate.Contracts.Commands.Subscriptions;

/// <summary>
/// Scheduled ahead of an automatic renewal when an upcoming-renewal lead time is configured. The handler only
/// sends if the subscription will still renew at <see cref="RenewsAtUtc"/> with a usable payment authorization.
/// </summary>
public sealed record SendUpcomingRenewalNoticeCommand(
    Guid SubscriptionId,
    DateTimeOffset RenewsAtUtc) : BaseCommand;
