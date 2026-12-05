using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.Domain.Subscriptions.ReadModels;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.Subscriptions.Features.ListAdminSubscriptionAnalyticsRenewals;

/// <summary>
/// Drill-down behind the successful and failed renewal counts: renewal events (not unique subscriptions) that
/// reached the requested terminal outcome inside the range. Pages are never cached.
/// </summary>
public sealed class ListAdminSubscriptionAnalyticsRenewalsHandler(
    ISubscriptionAnalyticsReadModelRepository repository,
    TimeProvider timeProvider,
    IOptions<SubscriptionAnalyticsOptions> options)
{
    private readonly SubscriptionAnalyticsOptions _options = options.Value;

    public async Task<SubscriptionAnalyticsRenewalRecordsResponse> HandleAsync(
        ListAdminSubscriptionAnalyticsRenewalsQuery query,
        CancellationToken cancellationToken)
    {
        var (filter, from, to) = SubscriptionAnalyticsHandlerSupport.Resolve(query.Analytics, timeProvider, _options);
        var (cursorCompletedAtUtc, cursorRenewalId) = CursorPagination.Decode(query.Cursor);
        var page = await repository.ListRenewalsAsync(
            new SubscriptionAnalyticsRenewalListRequest(
                filter,
                query.Outcome,
                cursorCompletedAtUtc,
                cursorRenewalId,
                query.Limit),
            cancellationToken);

        var nextCursor = page.HasMore
            ? CursorPagination.Encode(page.Items[^1].CompletedAtUtc, page.Items[^1].RenewalId)
            : null;
        return new SubscriptionAnalyticsRenewalRecordsResponse(
            from,
            to,
            query.Outcome.ToString(),
            page.TotalCount,
            page.Items.Select(row => new SubscriptionAnalyticsRenewalRecordResponse(
                row.RenewalId,
                row.SubscriptionId,
                row.TenantId,
                row.TenantName,
                row.BillingAccountOwnerType.ToString(),
                row.StakeholderId,
                row.BillingAccountDisplayName,
                row.PlanId,
                row.PlanCode,
                row.PlanName,
                row.ExpectedPrice,
                row.CurrencyId,
                row.CurrencyCode,
                row.BillingInterval.ToString(),
                query.Outcome.ToString(),
                row.TargetPeriodStartUtc,
                row.TargetPeriodEndUtc,
                row.CompletedAtUtc,
                row.AttemptCount,
                row.FailureCode,
                row.FailureReason,
                row.PaymentTransactionId,
                row.PaymentReference)).ToArray(),
            nextCursor);
    }
}
