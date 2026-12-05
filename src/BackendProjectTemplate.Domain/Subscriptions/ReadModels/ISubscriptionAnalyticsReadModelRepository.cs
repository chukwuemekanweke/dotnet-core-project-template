using BackendProjectTemplate.Domain.Common.Analytics;

namespace BackendProjectTemplate.Domain.Subscriptions.ReadModels;

public interface ISubscriptionAnalyticsReadModelRepository
{
    Task<SubscriptionAnalyticsSummaryReadModel> GetSummaryAsync(
        SubscriptionAnalyticsFilter filter,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SubscriptionAnalyticsTimelineRow>> GetTimelineAsync(
        SubscriptionAnalyticsFilter filter,
        Interval interval,
        CancellationToken cancellationToken);

    Task<SubscriptionAnalyticsRenewalsReadModel> GetRenewalsAsync(
        SubscriptionAnalyticsFilter filter,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SubscriptionAnalyticsPlanRow>> GetPlansAsync(
        SubscriptionAnalyticsFilter filter,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SubscriptionAnalyticsStatusRow>> GetStatusesAsync(
        SubscriptionAnalyticsFilter filter,
        CancellationToken cancellationToken);

    /// <summary>
    /// The subscriptions counted by one analytics figure, selected with the same predicates as the counts so
    /// that <see cref="SubscriptionAnalyticsSubscriptionPage.TotalCount"/> equals the reported figure.
    /// </summary>
    Task<SubscriptionAnalyticsSubscriptionPage> ListSubscriptionsAsync(
        SubscriptionAnalyticsSubscriptionListRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// The terminal renewals counted as successful or failed by the summary, timeline and renewals reports.
    /// </summary>
    Task<SubscriptionAnalyticsRenewalPage> ListRenewalsAsync(
        SubscriptionAnalyticsRenewalListRequest request,
        CancellationToken cancellationToken);
}
