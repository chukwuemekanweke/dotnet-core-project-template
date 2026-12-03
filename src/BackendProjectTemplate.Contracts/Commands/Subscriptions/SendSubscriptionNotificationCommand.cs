namespace BackendProjectTemplate.Contracts.Commands.Subscriptions;

/// <summary>
/// Asks the Consumer to email the billing-account owner about a subscription lifecycle change. Producers write
/// it in the same transaction as the state change; the handler re-reads committed state and decides whether the
/// notice still applies. <see cref="Kind"/> is one of <see cref="SubscriptionNotificationKinds"/>.
/// </summary>
public sealed record SendSubscriptionNotificationCommand(
    Guid SubscriptionId,
    string Kind) : BaseCommand;
