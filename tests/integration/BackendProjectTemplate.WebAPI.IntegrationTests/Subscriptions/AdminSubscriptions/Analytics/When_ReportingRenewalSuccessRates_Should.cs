using BackendProjectTemplate.Domain.Subscriptions;
using Shouldly;
using System.Net;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions.Analytics;

/// <summary>
/// Verifies the serialized renewal success-rate contract on both endpoints: an explicit JSON <c>null</c> when
/// the slice has no terminal (Fulfilled or Exhausted) renewal, and the two-decimal terminal ratio otherwise.
/// Each outcome lives on its own plan so a <c>planId</c> filter isolates it.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_ReportingRenewalSuccessRates_Should(ContainersFixture fixture)
    : SubscriptionAnalyticsIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnNullWithoutTerminalRenewalsAndTheTerminalRatioOtherwise()
    {
        // Given: renewal boundaries roughly ten days ago, so terminal outcomes complete inside the range.
        var exhaustedOnly = await CreatePlanAsync("EXHAUSTED", 100m, BillingInterval.Monthly, CurrencyId);
        var fulfilledOnly = await CreatePlanAsync("FULFILLED", 100m, BillingInterval.Monthly, CurrencyId);
        var mixed = await CreatePlanAsync("MIXED", 100m, BillingInterval.Monthly, CurrencyId);
        var pendingOnly = await CreatePlanAsync("PENDING", 100m, BillingInterval.Monthly, CurrencyId);
        var withoutRenewals = await CreatePlanAsync("NONE", 100m, BillingInterval.Monthly, CurrencyId);
        await SeedPaidSubscriptionAsync(exhaustedOnly, DaysAgo(40), autoRenew: true,
            new PaidLifecycle(Renewal: RenewalOutcome.Exhausted));
        await SeedPaidSubscriptionAsync(fulfilledOnly, DaysAgo(40), autoRenew: true,
            new PaidLifecycle(Renewal: RenewalOutcome.RecoveredAfterFailure));
        await SeedPaidSubscriptionAsync(mixed, DaysAgo(40), autoRenew: true,
            new PaidLifecycle(Renewal: RenewalOutcome.RecoveredAfterFailure));
        await SeedPaidSubscriptionAsync(mixed, DaysAgo(40), autoRenew: true,
            new PaidLifecycle(Renewal: RenewalOutcome.RecoveredAfterFailure));
        await SeedPaidSubscriptionAsync(mixed, DaysAgo(40), autoRenew: true,
            new PaidLifecycle(Renewal: RenewalOutcome.Exhausted));
        await SeedPaidSubscriptionAsync(pendingOnly, DaysAgo(20), autoRenew: true,
            new PaidLifecycle(Renewal: RenewalOutcome.Pending));
        await SeedPaidSubscriptionAsync(withoutRenewals, DaysAgo(20), autoRenew: false);
        var range = $"from={Today.AddDays(-30):yyyy-MM-dd}&to={Today:yyyy-MM-dd}&tenantId={TargetTenantId}";

        // When / Then
        var pending = await AssertRatesAsync($"{range}&planId={pendingOnly.Id}", expected: null);
        pending.GetProperty("pendingRenewals").GetInt64().ShouldBe(1);
        pending.GetProperty("successfulRenewals").GetInt64().ShouldBe(0);
        pending.GetProperty("failedRenewals").GetInt64().ShouldBe(0);
        await AssertRatesAsync($"{range}&planId={withoutRenewals.Id}", expected: null);
        await AssertRatesAsync($"{range}&planId={exhaustedOnly.Id}", expected: 0m);
        await AssertRatesAsync($"{range}&planId={fulfilledOnly.Id}", expected: 100m);
        var mixedRenewals = await AssertRatesAsync($"{range}&planId={mixed.Id}", expected: 66.67m);
        mixedRenewals.GetProperty("successfulRenewals").GetInt64().ShouldBe(2);
        mixedRenewals.GetProperty("failedRenewals").GetInt64().ShouldBe(1);

        // Then: a repeated (cached) request keeps the explicit null.
        await AssertRatesAsync($"{range}&planId={pendingOnly.Id}", expected: null);
    }

    /// <summary>Asserts both endpoints and returns the parsed renewals body for further checks.</summary>
    private async Task<JsonElement> AssertRatesAsync(string query, decimal? expected)
    {
        var summary = await GetJsonAsync($"{EndpointUrl.AdminSubscriptionAnalytics.SummaryV1}?{query}");
        var renewals = await GetJsonAsync($"{EndpointUrl.AdminSubscriptionAnalytics.RenewalsV1}?{query}");

        AssertRate(summary.GetProperty("renewalSuccessRate"), expected, query);
        AssertRate(renewals.GetProperty("successRate"), expected, query);
        return renewals;
    }

    private static void AssertRate(JsonElement rate, decimal? expected, string query)
    {
        if (expected is null)
        {
            rate.ValueKind.ShouldBe(JsonValueKind.Null, query);
            return;
        }

        rate.ValueKind.ShouldBe(JsonValueKind.Number, query);
        rate.GetDecimal().ShouldBe(expected.Value, query);
    }

    private async Task<JsonElement> GetJsonAsync(string url)
    {
        using var response = await Client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }
}
