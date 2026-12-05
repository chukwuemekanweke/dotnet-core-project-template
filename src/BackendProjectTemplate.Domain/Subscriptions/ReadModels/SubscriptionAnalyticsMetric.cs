namespace BackendProjectTemplate.Domain.Subscriptions.ReadModels;

/// <summary>
/// The subscription population behind one analytics figure. Each value selects exactly the subscriptions the
/// matching summary, timeline, plan or status count is computed from.
/// </summary>
public enum SubscriptionAnalyticsMetric
{
    /// <summary>Entitled at the end of the range (summary <c>ActiveSubscriptions</c>, plan breakdown).</summary>
    Active = 1,

    /// <summary>Activated inside the range (summary <c>NewSubscriptions</c>).</summary>
    New = 2,

    /// <summary>Ended inside the range without a replacement (summary <c>ChurnedSubscriptions</c>).</summary>
    Churned = 3,

    /// <summary>Active at the end of the range past their latest persisted period (summary <c>PastDueSubscriptions</c>).</summary>
    PastDue = 4,

    /// <summary>Active at the end of the range with cancellation requested (summary <c>CancelAtPeriodEndSubscriptions</c>).</summary>
    CancelAtPeriodEnd = 5,

    /// <summary>Latest recorded lifecycle status at the end of the range equals the requested status (statuses report).</summary>
    Status = 6
}
