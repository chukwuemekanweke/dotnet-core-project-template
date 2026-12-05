using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.Domain.Subscriptions.ReadModels;

namespace BackendProjectTemplate.Application.Subscriptions.Features.ListAdminSubscriptionAnalyticsRenewals;

public sealed record ListAdminSubscriptionAnalyticsRenewalsQuery(
    SubscriptionAnalyticsQuery Analytics,
    SubscriptionAnalyticsRenewalOutcome Outcome,
    string? Cursor,
    int Limit);
