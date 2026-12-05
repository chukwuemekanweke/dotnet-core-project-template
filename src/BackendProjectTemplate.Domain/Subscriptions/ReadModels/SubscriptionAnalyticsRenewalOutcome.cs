namespace BackendProjectTemplate.Domain.Subscriptions.ReadModels;

/// <summary>A terminal renewal outcome as counted by the renewals report.</summary>
public enum SubscriptionAnalyticsRenewalOutcome
{
    /// <summary><see cref="SubscriptionRenewalStatus.Fulfilled"/>.</summary>
    Successful = 1,

    /// <summary><see cref="SubscriptionRenewalStatus.Exhausted"/>.</summary>
    Failed = 2
}
