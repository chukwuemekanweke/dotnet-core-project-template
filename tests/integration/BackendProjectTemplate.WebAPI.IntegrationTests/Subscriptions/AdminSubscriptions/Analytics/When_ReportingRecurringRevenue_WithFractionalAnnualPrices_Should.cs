using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.Domain.Subscriptions;
using Shouldly;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions.Analytics;

/// <summary>
/// Monetary precision regression: annual prices that are not divisible by 12, several subscriptions per
/// currency, two currencies and a complimentary allocation. MRR stays unrounded decimal minor units summed
/// before normalization, ARR derives from that unrounded MRR, currencies never mix, and the final timeline
/// bucket matches the summary exactly.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_ReportingRecurringRevenue_WithFractionalAnnualPrices_Should(ContainersFixture fixture)
    : SubscriptionAnalyticsIntegrationTestBase(fixture)
{
    [Fact]
    public async Task KeepUnroundedDecimalMinorUnitsPerCurrencyAndReconcileTimelineWithSummary()
    {
        // Given: currency A holds two 1 000 annual subscriptions and one 99 monthly subscription; currency B one
        // 1 001 annual subscription; the tenant also holds a complimentary allocation of the 750 000 base plan.
        var secondCurrencyId = await CreateCurrencyAsync();
        var annualA = await CreatePlanAsync("ANNUALA", 1_000m, BillingInterval.Yearly, CurrencyId);
        var monthlyA = await CreatePlanAsync("MONTHLYA", 99m, BillingInterval.Monthly, CurrencyId);
        var annualB = await CreatePlanAsync("ANNUALB", 1_001m, BillingInterval.Yearly, secondCurrencyId);
        await SeedPaidSubscriptionAsync(annualA, DaysAgo(12), autoRenew: false);
        await SeedPaidSubscriptionAsync(annualA, DaysAgo(9), autoRenew: false);
        await SeedPaidSubscriptionAsync(monthlyA, DaysAgo(6), autoRenew: false);
        await SeedPaidSubscriptionAsync(annualB, DaysAgo(3), autoRenew: false);
        await AllocateSuccessfullyAsync(TenantAllocation(endAtUtc: UtcNow().AddDays(20)));
        var range = $"from={Today.AddDays(-30):yyyy-MM-dd}&to={Today:yyyy-MM-dd}&tenantId={TargetTenantId}";
        var expectedA = SubscriptionRevenueMath.NormalizeMrr(99m, BillingInterval.Monthly) +
            SubscriptionRevenueMath.NormalizeMrr(2_000m, BillingInterval.Yearly);
        var expectedB = SubscriptionRevenueMath.NormalizeMrr(1_001m, BillingInterval.Yearly);

        // When
        var summary = await GetAsync<SubscriptionAnalyticsSummaryResponse>(
            $"{EndpointUrl.AdminSubscriptionAnalytics.SummaryV1}?{range}");
        var timeline = await GetAsync<SubscriptionAnalyticsTimelineResponse>(
            $"{EndpointUrl.AdminSubscriptionAnalytics.TimelineV1}?{range}&interval=Day");

        // Then: one entry per currency, unrounded, with the complimentary allocation excluded.
        summary.Revenues.Count.ShouldBe(2);
        var revenueA = summary.Revenues.Single(item => item.CurrencyId == CurrencyId);
        var revenueB = summary.Revenues.Single(item => item.CurrencyId == secondCurrencyId);
        revenueA.Mrr.ShouldBe(expectedA);
        revenueB.Mrr.ShouldBe(expectedB);
        revenueA.Mrr.ShouldBe(99m + 2_000m / 12m);
        // Rounding each subscription first would lose a fraction of a minor unit per subscription.
        revenueA.Mrr.ShouldNotBe(99m + 2 * decimal.Round(1_000m / 12m, 2));
        (revenueA.Mrr - decimal.Truncate(revenueA.Mrr)).ShouldBeGreaterThan(0m);
        revenueA.Arr.ShouldBe(SubscriptionRevenueMath.ToArr(expectedA));
        revenueB.Arr.ShouldBe(SubscriptionRevenueMath.ToArr(expectedB));

        // Then: the final timeline bucket is the summary, value for value.
        timeline.Buckets[^1].PeriodEnd.ShouldBe(Today);
        timeline.Buckets[^1].Revenues.ShouldBe(summary.Revenues, ignoreOrder: false);
        timeline.Buckets[^1].ActiveSubscriptions.ShouldBe(summary.ActiveSubscriptions);

        // Then: the wire format carries the full decimal precision (display rounding is the client's job).
        using var raw = await Client.GetAsync($"{EndpointUrl.AdminSubscriptionAnalytics.SummaryV1}?{range}");
        raw.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await raw.Content.ReadAsStringAsync());
        var rawMrrB = json.RootElement.GetProperty("revenues").EnumerateArray()
            .Single(item => item.GetProperty("currencyId").GetGuid() == secondCurrencyId)
            .GetProperty("mrr")
            .GetRawText();
        rawMrrB.Split('.')[1].Length.ShouldBeGreaterThan(2, rawMrrB);
        decimal.Parse(rawMrrB, CultureInfo.InvariantCulture).ShouldBe(expectedB);
    }
}
