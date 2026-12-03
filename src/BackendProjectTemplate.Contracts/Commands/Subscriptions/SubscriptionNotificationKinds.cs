namespace BackendProjectTemplate.Contracts.Commands.Subscriptions;

public static class SubscriptionNotificationKinds
{
    public const string Activated = "activated";
    public const string Allocated = "allocated";
    public const string CancellationScheduled = "cancellation_scheduled";
    public const string Cancelled = "cancelled";
    public const string TrialExpired = "trial_expired";
}
