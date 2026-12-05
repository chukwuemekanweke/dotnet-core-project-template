namespace BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptions.Analytics;

public sealed class AdminSubscriptionAnalyticsSubscriptionsRequest : AdminSubscriptionAnalyticsRequest
{
    public string? Metric { get; init; }
    public string? Status { get; init; }
    public string? Cursor { get; init; }
    public int Limit { get; init; } = 20;
}
