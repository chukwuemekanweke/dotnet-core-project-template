using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.Domain.Subscriptions.ReadModels;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.Subscriptions.Features.ListAdminSubscriptionAnalyticsSubscriptions;

/// <summary>
/// Drill-down behind a subscription analytics figure. The range and filters resolve exactly as for the reports,
/// and the repository selects the population with the reports' own predicates. Pages are never cached, so the
/// total can be fresher than a cached report for at most the report's cache TTL.
/// </summary>
public sealed class ListAdminSubscriptionAnalyticsSubscriptionsHandler(
    ISubscriptionAnalyticsReadModelRepository repository,
    TimeProvider timeProvider,
    IOptions<SubscriptionAnalyticsOptions> options)
{
    private readonly SubscriptionAnalyticsOptions _options = options.Value;

    public async Task<SubscriptionAnalyticsSubscriptionsResponse> HandleAsync(
        ListAdminSubscriptionAnalyticsSubscriptionsQuery query,
        CancellationToken cancellationToken)
    {
        var (filter, from, to) = SubscriptionAnalyticsHandlerSupport.Resolve(query.Analytics, timeProvider, _options);
        var (cursorCreatedAtUtc, cursorSubscriptionId) = CursorPagination.Decode(query.Cursor);
        var page = await repository.ListSubscriptionsAsync(
            new SubscriptionAnalyticsSubscriptionListRequest(
                filter,
                query.Metric,
                query.Metric == SubscriptionAnalyticsMetric.Status ? query.Status : null,
                cursorCreatedAtUtc,
                cursorSubscriptionId,
                query.Limit),
            cancellationToken);

        var nextCursor = page.HasMore
            ? CursorPagination.Encode(page.Items[^1].CreatedAtUtc, page.Items[^1].SubscriptionId)
            : null;
        return new SubscriptionAnalyticsSubscriptionsResponse(
            from,
            to,
            filter.SnapshotUtc,
            query.Metric.ToString(),
            query.Metric == SubscriptionAnalyticsMetric.Status ? query.Status?.ToString() : null,
            page.TotalCount,
            page.Items.Select(ToResponse).ToArray(),
            nextCursor);
    }

    private static SubscriptionAnalyticsSubscriptionResponse ToResponse(SubscriptionAnalyticsSubscriptionRow row) =>
        new(
            row.SubscriptionId,
            row.TenantId,
            row.TenantName,
            row.BillingAccountId,
            row.BillingAccountOwnerType.ToString(),
            row.StakeholderId,
            row.BillingAccountDisplayName,
            row.PlanId,
            row.PlanCode,
            row.PlanName,
            row.Status.ToString(),
            row.CurrencyId,
            row.CurrencyCode,
            row.RecurringPrice,
            row.BillingInterval?.ToString(),
            row.IsComplimentary,
            row.CreatedAtUtc,
            row.EntitlementStartUtc,
            row.EntitlementEndUtc,
            row.CurrentPeriodEndUtc,
            row.NextBillingAtUtc,
            row.AutoRenew,
            row.CancelAtPeriodEnd,
            row.CancellationRequestedAtUtc,
            row.CancelledAtUtc,
            row.EndedAtUtc);
}
