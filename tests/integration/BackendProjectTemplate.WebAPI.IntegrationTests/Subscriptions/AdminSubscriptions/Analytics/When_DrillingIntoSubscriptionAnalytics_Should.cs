using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions.Analytics;

/// <summary>
/// Every drill-down must list exactly the population its figure counts, for the current period and for a
/// historical one, using the reports' own predicates rather than current state.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_DrillingIntoSubscriptionAnalytics_Should(ContainersFixture fixture)
    : SubscriptionAnalyticsIntegrationTestBase(fixture)
{
    private SubscriptionPlan _monthly = null!;
    private SubscriptionPlan _annual = null!;
    private Guid _expiredId;
    private Guid _cancellingId;
    private Guid _replacedId;
    private Guid _cancelledId;
    private Guid _recoveredId;
    private Guid _annualId;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        // The lifecycles of When_ReconstructingHistoricalSubscriptionAnalytics_Should (D = today, noon UTC):
        //   recovered   monthly, active D-40; first renewal attempt declined, retry paid
        //   annual      yearly,  active D-20 (second currency)
        //   expired     monthly, active D-50; renewal exhausted, ended D-15 (churn)
        //   cancelling  monthly, active D-10; cancellation at period end requested D-5
        //   replaced    monthly, active D-40; cancelled D-13 and replaced at that instant (not churn)
        //   replacement monthly, same BillingAccount, active D-13
        //   cancelled   monthly, active D-25; cancelled immediately D-8 (churn)
        //   unpaid      purchase expired D-3 without ever being paid
        //   allocation  complimentary allocation of the base plan, active now
        var secondCurrencyId = await CreateCurrencyAsync();
        _monthly = await CreatePlanAsync("MONTHLY", 100m, BillingInterval.Monthly, CurrencyId);
        _annual = await CreatePlanAsync("ANNUAL", 1_200m, BillingInterval.Yearly, secondCurrencyId);
        _recoveredId = await SeedPaidSubscriptionAsync(_monthly, DaysAgo(40), autoRenew: true,
            new PaidLifecycle(Renewal: RenewalOutcome.RecoveredAfterFailure));
        _annualId = await SeedPaidSubscriptionAsync(_annual, DaysAgo(20), autoRenew: false);
        _expiredId = await SeedPaidSubscriptionAsync(_monthly, DaysAgo(50), autoRenew: true,
            new PaidLifecycle(Renewal: RenewalOutcome.Exhausted, EndAtUtc: DaysAgo(15)));
        _cancellingId = await SeedPaidSubscriptionAsync(_monthly, DaysAgo(10), autoRenew: true,
            new PaidLifecycle(ScheduleCancellationAtUtc: DaysAgo(5)));
        var replacedOwnerId = await AddTargetStakeholderAsync();
        _replacedId = await SeedPaidSubscriptionAsync(_monthly, DaysAgo(40), autoRenew: true,
            new PaidLifecycle(CancelImmediatelyAtUtc: DaysAgo(13), StakeholderId: replacedOwnerId));
        await SeedPaidSubscriptionAsync(_monthly, DaysAgo(13), autoRenew: false,
            new PaidLifecycle(StakeholderId: replacedOwnerId));
        _cancelledId = await SeedPaidSubscriptionAsync(_monthly, DaysAgo(25), autoRenew: false,
            new PaidLifecycle(CancelImmediatelyAtUtc: DaysAgo(8)));
        await SeedUnpaidExpiredPurchaseAsync(_monthly, DaysAgo(3));
        await AllocateSuccessfullyAsync(TenantAllocation(endAtUtc: UtcNow().AddDays(25)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-17)]
    public async Task ListExactlyTheSubscriptionsAndRenewalsEachFigureCounts(int toDays)
    {
        // Given
        var range = Range(-30, toDays);
        var summary = await GetAsync<SubscriptionAnalyticsSummaryResponse>(
            $"{EndpointUrl.AdminSubscriptionAnalytics.SummaryV1}?{range}");

        // Then: each KPI's drill-down is its population, in full.
        (await AllSubscriptionsAsync(range, "Active")).Count.ShouldBe((int)summary.ActiveSubscriptions);
        (await AllSubscriptionsAsync(range, "New")).Count.ShouldBe((int)summary.NewSubscriptions);
        (await AllSubscriptionsAsync(range, "Churned")).Count.ShouldBe((int)summary.ChurnedSubscriptions);
        (await AllSubscriptionsAsync(range, "PastDue")).Count.ShouldBe((int)summary.PastDueSubscriptions);
        (await AllSubscriptionsAsync(range, "CancelAtPeriodEnd")).Count
            .ShouldBe((int)summary.CancelAtPeriodEndSubscriptions);
        (await AllRenewalsAsync(range, "Successful")).Count.ShouldBe((int)summary.SuccessfulRenewals);
        (await AllRenewalsAsync(range, "Failed")).Count.ShouldBe((int)summary.FailedRenewals);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-17)]
    public async Task ListExactlyThePlanAndStatusSegments(int toDays)
    {
        // Given
        var range = Range(-30, toDays);
        var plans = await GetAsync<SubscriptionAnalyticsPlansResponse>(
            $"{EndpointUrl.AdminSubscriptionAnalytics.PlansV1}?{range}");
        var statuses = await GetAsync<SubscriptionAnalyticsStatusesResponse>(
            $"{EndpointUrl.AdminSubscriptionAnalytics.StatusesV1}?{range}");
        plans.Plans.ShouldNotBeEmpty();
        statuses.Statuses.ShouldNotBeEmpty();

        // Then: a plan segment is the active population narrowed by plan.
        foreach (var plan in plans.Plans)
        {
            var items = await AllSubscriptionsAsync($"{range}&planId={plan.PlanId}", "Active");
            items.Count.ShouldBe((int)plan.SubscriptionCount);
            items.ShouldAllBe(item => item.PlanId == plan.PlanId);
        }

        // Then: a status segment is the subscriptions whose latest status at the snapshot is that status.
        foreach (var status in statuses.Statuses)
        {
            (await AllSubscriptionsAsync(range, "Status", status.Status)).Count
                .ShouldBe((int)status.SubscriptionCount);
        }
    }

    [Fact]
    public async Task UseHistoricalMembershipRatherThanCurrentState()
    {
        // Then: at the end of D-17 the expired, replaced and cancelled subscriptions were still active (and the
        // expired one was past due), although all three have ended since.
        var historicalActive = await AllSubscriptionsAsync(Range(-30, -17), "Active");
        historicalActive.Select(item => item.SubscriptionId)
            .ShouldBe([_recoveredId, _annualId, _expiredId, _replacedId, _cancelledId], ignoreOrder: true);
        historicalActive.Single(item => item.SubscriptionId == _expiredId).Status.ShouldBe("Expired");
        (await AllSubscriptionsAsync(Range(-30, -17), "PastDue")).Single().SubscriptionId.ShouldBe(_expiredId);
        (await AllSubscriptionsAsync(Range(-30, -17), "CancelAtPeriodEnd")).ShouldBeEmpty();

        // Then: churn follows the replacement rule; the replaced subscription is not churn.
        (await AllSubscriptionsAsync(Range(-30, 0), "Churned")).Select(item => item.SubscriptionId)
            .ShouldBe([_expiredId, _cancelledId], ignoreOrder: true);
        var cancelling = (await AllSubscriptionsAsync(Range(-30, 0), "CancelAtPeriodEnd")).Single();
        cancelling.SubscriptionId.ShouldBe(_cancellingId);
        cancelling.Status.ShouldBe("Active");
        cancelling.CancelAtPeriodEnd.ShouldBeTrue();
        cancelling.CancellationRequestedAtUtc.ShouldBe(DaysAgo(5));

        // Then: the complimentary allocation counts as active but is marked as non-revenue.
        var active = await AllSubscriptionsAsync(Range(-30, 0), "Active");
        active.Single(item => item.PlanId == PlanId).IsComplimentary.ShouldBeTrue();
        active.Where(item => item.PlanId != PlanId).ShouldAllBe(item => !item.IsComplimentary);
        var recovered = active.Single(item => item.SubscriptionId == _recoveredId);
        recovered.RecurringPrice.ShouldBe(100m);
        recovered.BillingInterval.ShouldBe("Monthly");
        (await AllSubscriptionsAsync($"{Range(-30, 0)}&currencyId={_annual.CurrencyId}", "Active"))
            .ShouldHaveSingleItem().SubscriptionId.ShouldBe(_annualId);

        // Then: another tenant's filter returns nothing from this tenant.
        var foreign = $"from={Today.AddDays(-30):yyyy-MM-dd}&to={Today:yyyy-MM-dd}&tenantId={ForeignTenantId}";
        var foreignPage = await FirstPageAsync(foreign, "Active");
        foreignPage.TotalCount.ShouldBe(0);
        foreignPage.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task ListRenewalEventsWithTheirOutcomeDetails()
    {
        var failed = (await AllRenewalsAsync(Range(-60, 0), "Failed")).ShouldHaveSingleItem();
        failed.SubscriptionId.ShouldBe(_expiredId);
        failed.Outcome.ShouldBe("Failed");
        failed.AttemptCount.ShouldBe(2);
        failed.FailureCode.ShouldBe("declined");
        failed.FailureReason.ShouldBe("Card declined");
        failed.PaymentReference.ShouldNotBeNullOrWhiteSpace();
        failed.PaymentTransactionId.ShouldNotBeNull();

        var successful = (await AllRenewalsAsync(Range(-60, 0), "Successful")).ShouldHaveSingleItem();
        successful.SubscriptionId.ShouldBe(_recoveredId);
        successful.FailureReason.ShouldBeNull();
        successful.ExpectedPrice.ShouldBe(100m);
        successful.PlanId.ShouldBe(_monthly.Id);
        successful.CompletedAtUtc.ShouldBeGreaterThan(successful.TargetPeriodStartUtc);

        (await AllRenewalsAsync(Range(-8, 0), "Failed")).ShouldBeEmpty();
    }

    [Fact]
    public async Task ReconcileTimelineBucketsWithBucketDrillDowns()
    {
        // Given
        // Monthly buckets: the first one starts before the range and must be clamped to it.
        var range = Range(-45, 0);
        var timeline = await GetAsync<SubscriptionAnalyticsTimelineResponse>(
            $"{EndpointUrl.AdminSubscriptionAnalytics.TimelineV1}?{range}&interval=Month");
        var from = Today.AddDays(-45);
        timeline.Buckets[0].PeriodStart.ShouldBeLessThanOrEqualTo(from);

        // Then: a bucket's drill-down uses the bucket's days, clamped to the reporting range.
        foreach (var bucket in timeline.Buckets)
        {
            var start = bucket.PeriodStart < from ? from : bucket.PeriodStart;
            var bucketRange = $"from={start:yyyy-MM-dd}&to={bucket.PeriodEnd:yyyy-MM-dd}&tenantId={TargetTenantId}";
            (await FirstPageAsync(bucketRange, "Active")).TotalCount.ShouldBe(bucket.ActiveSubscriptions);
            (await FirstPageAsync(bucketRange, "New")).TotalCount.ShouldBe(bucket.NewSubscriptions);
            (await FirstPageAsync(bucketRange, "Churned")).TotalCount.ShouldBe(bucket.ChurnedSubscriptions);
            (await RenewalPageAsync(bucketRange, "Successful", null)).TotalCount.ShouldBe(bucket.SuccessfulRenewals);
            (await RenewalPageAsync(bucketRange, "Failed", null)).TotalCount.ShouldBe(bucket.FailedRenewals);
        }
    }

    [Fact]
    public async Task PageWithCursorsWithoutRepeatingOrSkipping()
    {
        // Given
        var range = Range(-30, -17);

        // When
        var first = await PageAsync(range, "Active", null, null, limit: 3);
        var second = await PageAsync(range, "Active", null, first.NextCursor, limit: 3);

        // Then
        first.TotalCount.ShouldBe(5);
        first.Items.Count.ShouldBe(3);
        first.NextCursor.ShouldNotBeNull();
        second.TotalCount.ShouldBe(5);
        second.Items.Count.ShouldBe(2);
        second.NextCursor.ShouldBeNull();
        first.Items.Concat(second.Items).Select(item => item.SubscriptionId).Distinct().Count().ShouldBe(5);
        first.Items.Select(item => item.CreatedAtUtc).ShouldBeInOrder(SortDirection.Descending);
        first.Metric.ShouldBe("Active");
        first.From.ShouldBe(Today.AddDays(-30));
        first.To.ShouldBe(Today.AddDays(-17));
    }

    [Fact]
    public async Task RejectInvalidDrillDownRequests()
    {
        var range = Range(-30, 0);
        foreach (var query in new[]
                 {
                     $"{EndpointUrl.AdminSubscriptionAnalytics.SubscriptionsV1}?{range}",
                     $"{EndpointUrl.AdminSubscriptionAnalytics.SubscriptionsV1}?{range}&metric=Revenue",
                     $"{EndpointUrl.AdminSubscriptionAnalytics.SubscriptionsV1}?{range}&metric=Status",
                     $"{EndpointUrl.AdminSubscriptionAnalytics.SubscriptionsV1}?{range}&metric=Active&status=Active",
                     $"{EndpointUrl.AdminSubscriptionAnalytics.SubscriptionsV1}?{range}&metric=Active&limit=101",
                     $"{EndpointUrl.AdminSubscriptionAnalytics.SubscriptionsV1}?{range}&metric=Active&cursor=not-a-cursor",
                     $"{EndpointUrl.AdminSubscriptionAnalytics.SubscriptionsV1}?from=2025-01-01&to=2026-12-31&metric=Active",
                     $"{EndpointUrl.AdminSubscriptionAnalytics.RenewalRecordsV1}?{range}",
                     $"{EndpointUrl.AdminSubscriptionAnalytics.RenewalRecordsV1}?{range}&outcome=Pending"
                 })
        {
            using var response = await Client.GetAsync(query);
            var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
            problem.GetProperty("errors").EnumerateObject().ShouldNotBeEmpty(query);
        }
    }

    private string Range(int fromDays, int toDays) =>
        $"from={Today.AddDays(fromDays):yyyy-MM-dd}&to={Today.AddDays(toDays):yyyy-MM-dd}&tenantId={TargetTenantId}";

    private Task<SubscriptionAnalyticsSubscriptionsResponse> FirstPageAsync(string range, string metric) =>
        PageAsync(range, metric, null, null, limit: 100);

    private Task<SubscriptionAnalyticsSubscriptionsResponse> PageAsync(
        string range,
        string metric,
        string? status,
        string? cursor,
        int limit) =>
        GetAsync<SubscriptionAnalyticsSubscriptionsResponse>(
            $"{EndpointUrl.AdminSubscriptionAnalytics.SubscriptionsV1}?{range}&metric={metric}&limit={limit}" +
            (status is null ? string.Empty : $"&status={status}") +
            (cursor is null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}"));

    /// <summary>
    /// The whole population in one page (cursor walking is covered by
    /// <see cref="PageWithCursorsWithoutRepeatingOrSkipping"/>), checked against its own total.
    /// </summary>
    private async Task<List<SubscriptionAnalyticsSubscriptionResponse>> AllSubscriptionsAsync(
        string range,
        string metric,
        string? status = null)
    {
        var page = await PageAsync(range, metric, status, null, limit: 100);
        page.NextCursor.ShouldBeNull();
        page.Items.Select(item => item.SubscriptionId).Distinct().Count().ShouldBe(page.Items.Count);
        page.Items.Count.ShouldBe((int)page.TotalCount);
        return [.. page.Items];
    }

    private Task<SubscriptionAnalyticsRenewalRecordsResponse> RenewalPageAsync(
        string range,
        string outcome,
        string? cursor,
        int limit = 100) =>
        GetAsync<SubscriptionAnalyticsRenewalRecordsResponse>(
            $"{EndpointUrl.AdminSubscriptionAnalytics.RenewalRecordsV1}?{range}&outcome={outcome}&limit={limit}" +
            (cursor is null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}"));

    private async Task<List<SubscriptionAnalyticsRenewalRecordResponse>> AllRenewalsAsync(string range, string outcome)
    {
        var page = await RenewalPageAsync(range, outcome, null);
        page.Outcome.ShouldBe(outcome);
        page.NextCursor.ShouldBeNull();
        page.Items.Count.ShouldBe((int)page.TotalCount);
        return [.. page.Items];
    }
}
