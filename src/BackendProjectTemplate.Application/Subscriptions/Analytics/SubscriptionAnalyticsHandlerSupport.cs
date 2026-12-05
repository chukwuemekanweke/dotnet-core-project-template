using BackendProjectTemplate.Domain.Common.Analytics;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.ReadModels;

namespace BackendProjectTemplate.Application.Subscriptions.Analytics;

internal static class SubscriptionAnalyticsHandlerSupport
{
    public static (SubscriptionAnalyticsFilter Filter, DateOnly From, DateOnly To) Resolve(
        SubscriptionAnalyticsQuery query,
        TimeProvider timeProvider,
        SubscriptionAnalyticsOptions options)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var to = query.To ?? today;
        var from = query.From ?? to.AddDays(-(options.DefaultRangeDays - 1));
        var fromUtc = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var toExclusiveUtc = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        return (new SubscriptionAnalyticsFilter(
            fromUtc,
            toExclusiveUtc,
            toExclusiveUtc.AddTicks(-1),
            query.PlanId,
            query.OwnerType,
            query.TenantId,
            query.CurrencyId), from, to);
    }

    /// <summary>
    /// Terminal renewal success rate: <c>Fulfilled</c> renewals over <c>Fulfilled + Exhausted</c>, using the
    /// shared two-decimal percentage rounding. Returns <see langword="null"/> when there is no terminal
    /// renewal, because an empty denominator is "no data", not a 0% success rate.
    /// </summary>
    public static decimal? RenewalSuccessRate(long successfulRenewals, long failedRenewals)
    {
        var terminalRenewals = successfulRenewals + failedRenewals;
        return terminalRenewals == 0
            ? null
            : AnalyticsMath.Percentage(successfulRenewals, terminalRenewals);
    }

    public static IReadOnlyList<SubscriptionAnalyticsRevenueResponse> MapRevenues(
        IReadOnlyList<SubscriptionAnalyticsRevenueRow> rows) =>
        rows.Select(row => new SubscriptionAnalyticsRevenueResponse(
            row.CurrencyId,
            row.CurrencyCode,
            row.Mrr,
            SubscriptionRevenueMath.ToArr(row.Mrr))).ToArray();
}
