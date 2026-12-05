using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.ReadModels;

namespace BackendProjectTemplate.Application.Subscriptions.Features.ListAdminSubscriptionAnalyticsSubscriptions;

public sealed record ListAdminSubscriptionAnalyticsSubscriptionsQuery(
    SubscriptionAnalyticsQuery Analytics,
    SubscriptionAnalyticsMetric Metric,
    SubscriptionStatus? Status,
    string? Cursor,
    int Limit);
