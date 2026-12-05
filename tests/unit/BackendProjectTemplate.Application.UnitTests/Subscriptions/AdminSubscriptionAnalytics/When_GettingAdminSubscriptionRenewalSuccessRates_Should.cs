using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.Application.Subscriptions.Features.GetAdminSubscriptionAnalyticsRenewals;
using BackendProjectTemplate.Application.Subscriptions.Features.GetAdminSubscriptionAnalyticsSummary;
using BackendProjectTemplate.Domain.Common.Caching;
using BackendProjectTemplate.Domain.Subscriptions.ReadModels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;
using System.Collections.Concurrent;

namespace BackendProjectTemplate.Application.UnitTests.Subscriptions.AdminSubscriptionAnalytics;

public sealed class When_GettingAdminSubscriptionRenewalSuccessRates_Should
{
    private static readonly SubscriptionAnalyticsQuery Query = new(
        new DateOnly(2026, 11, 1),
        new DateOnly(2026, 11, 30),
        null,
        null,
        null,
        null);

    public static TheoryData<long, long, long, decimal?> Outcomes => new()
    {
        { 0, 0, 0, null },     // no renewal data at all
        { 0, 0, 4, null },     // pending/retrying renewals only: not terminal, so still no rate
        { 0, 2, 1, 0m },       // exhausted only: a genuine 0%
        { 3, 0, 1, 100m },     // fulfilled only
        { 2, 1, 0, 66.67m },   // mixed outcomes keep two-decimal rounding
        { 1, 2, 0, 33.33m },
        { 1, 31, 0, 3.12m }    // 3.125 keeps the existing banker's (to-even) midpoint policy
    };

    [Theory]
    [MemberData(nameof(Outcomes))]
    public async Task ReportNullWithoutTerminalRenewalsAndTheTerminalRatioOtherwise(
        long successful,
        long failed,
        long pending,
        decimal? expected)
    {
        var repository = Substitute.For<ISubscriptionAnalyticsReadModelRepository>();
        repository.GetSummaryAsync(Arg.Any<SubscriptionAnalyticsFilter>(), Arg.Any<CancellationToken>())
            .Returns(new SubscriptionAnalyticsSummaryReadModel(0, 0, 0, 0, 0, successful, failed, []));
        repository.GetRenewalsAsync(Arg.Any<SubscriptionAnalyticsFilter>(), Arg.Any<CancellationToken>())
            .Returns(new SubscriptionAnalyticsRenewalsReadModel(successful, failed, failed * 2, pending, 0));
        var cache = new RecordingJsonCache();
        var analyticsCache = new SubscriptionAnalyticsCache(cache, Substitute.For<ILogger<SubscriptionAnalyticsCache>>());
        var options = Options.Create(new SubscriptionAnalyticsOptions());
        var timeProvider = SubscriptionAnalyticsHandlerTestContext.CreateTimeProvider();

        var summary = await new GetAdminSubscriptionAnalyticsSummaryHandler(repository, analyticsCache, timeProvider, options)
            .HandleAsync(Query, CancellationToken.None);
        var renewals = await new GetAdminSubscriptionAnalyticsRenewalsHandler(repository, analyticsCache, timeProvider, options)
            .HandleAsync(Query, CancellationToken.None);

        summary.RenewalSuccessRate.ShouldBe(expected);
        renewals.SuccessRate.ShouldBe(expected);
        summary.SuccessfulRenewals.ShouldBe(successful);
        summary.FailedRenewals.ShouldBe(failed);
        renewals.PendingRenewals.ShouldBe(pending);

        // Cached responses come back with the same nullable value, under the bumped contract version only, so
        // zero rates cached by the previous contract can never be served.
        (await new GetAdminSubscriptionAnalyticsSummaryHandler(repository, analyticsCache, timeProvider, options)
            .HandleAsync(Query, CancellationToken.None)).RenewalSuccessRate.ShouldBe(expected);
        (await new GetAdminSubscriptionAnalyticsRenewalsHandler(repository, analyticsCache, timeProvider, options)
            .HandleAsync(Query, CancellationToken.None)).SuccessRate.ShouldBe(expected);
        await repository.Received(1).GetSummaryAsync(Arg.Any<SubscriptionAnalyticsFilter>(), Arg.Any<CancellationToken>());
        await repository.Received(1).GetRenewalsAsync(Arg.Any<SubscriptionAnalyticsFilter>(), Arg.Any<CancellationToken>());
        cache.Keys.Count.ShouldBe(2);
        cache.Keys.ShouldAllBe(key => key.StartsWith("subscriptions:analytics:v2:", StringComparison.Ordinal));
    }

    private sealed class RecordingJsonCache : IJsonCache
    {
        private readonly ConcurrentDictionary<string, object> _values = new(StringComparer.Ordinal);

        public ICollection<string> Keys => _values.Keys;

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken) =>
            Task.FromResult(_values.TryGetValue(key, out var value) ? (T?)value : default);

        public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken)
        {
            _values[key] = value!;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken)
        {
            _values.TryRemove(key, out _);
            return Task.CompletedTask;
        }

        public async Task<T?> GetAndRemoveAsync<T>(string key, CancellationToken cancellationToken)
        {
            var value = await GetAsync<T>(key, cancellationToken);
            await RemoveAsync(key, cancellationToken);
            return value;
        }
    }
}
