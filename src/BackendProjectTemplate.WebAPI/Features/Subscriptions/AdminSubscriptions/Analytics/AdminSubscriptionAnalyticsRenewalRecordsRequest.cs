namespace BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptions.Analytics;

public sealed class AdminSubscriptionAnalyticsRenewalRecordsRequest : AdminSubscriptionAnalyticsRequest
{
    public string? Outcome { get; init; }
    public string? Cursor { get; init; }
    public int Limit { get; init; } = 20;
}
