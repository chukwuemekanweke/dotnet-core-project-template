using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptions.Analytics;
using Microsoft.Extensions.Options;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Subscriptions.AdminSubscriptions.Analytics;

public sealed class When_ValidatingAdminSubscriptionAnalyticsDrillDowns_Should
{
    private static readonly FixedTimeProvider Clock = new(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));

    private readonly AdminSubscriptionAnalyticsSubscriptionsValidator _subscriptions =
        new(Options.Create(new SubscriptionAnalyticsOptions()), Clock);

    private readonly AdminSubscriptionAnalyticsRenewalRecordsValidator _renewals =
        new(Options.Create(new SubscriptionAnalyticsOptions()), Clock);

    [Theory]
    [InlineData("Active", null)]
    [InlineData("new", null)]
    [InlineData("Churned", null)]
    [InlineData("PastDue", null)]
    [InlineData("CancelAtPeriodEnd", null)]
    [InlineData("Status", "Expired")]
    [InlineData("status", "active")]
    public async Task AcceptEveryMetric(string metric, string? status) =>
        (await _subscriptions.ValidateAsync(new AdminSubscriptionAnalyticsSubscriptionsRequest
        {
            Metric = metric,
            Status = status,
            Cursor = CursorPagination.Encode(Clock.GetUtcNow(), Guid.CreateVersion7())
        })).IsValid.ShouldBeTrue();

    [Theory]
    [InlineData(null, null, 20)]
    [InlineData("Revenue", null, 20)]
    [InlineData("2", null, 20)]
    [InlineData("Status", null, 20)]
    [InlineData("Status", "PastDue", 20)]
    [InlineData("Active", "Active", 20)]
    [InlineData("Active", null, 0)]
    [InlineData("Active", null, 101)]
    public async Task RejectUnsupportedSubscriptionDrillDowns(string? metric, string? status, int limit) =>
        (await _subscriptions.ValidateAsync(new AdminSubscriptionAnalyticsSubscriptionsRequest
        {
            Metric = metric,
            Status = status,
            Limit = limit
        })).IsValid.ShouldBeFalse();

    [Fact]
    public async Task RejectAnUndecodableCursorAndAnInvalidRange()
    {
        (await _subscriptions.ValidateAsync(new AdminSubscriptionAnalyticsSubscriptionsRequest
        {
            Metric = "Active",
            Cursor = "not-a-cursor"
        })).IsValid.ShouldBeFalse();
        (await _subscriptions.ValidateAsync(new AdminSubscriptionAnalyticsSubscriptionsRequest
        {
            Metric = "Active",
            From = new DateOnly(2025, 11, 19),
            To = new DateOnly(2026, 11, 20)
        })).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Successful", true)]
    [InlineData("failed", true)]
    [InlineData(null, false)]
    [InlineData("Pending", false)]
    [InlineData("1", false)]
    public async Task AcceptOnlyTerminalRenewalOutcomes(string? outcome, bool valid) =>
        (await _renewals.ValidateAsync(new AdminSubscriptionAnalyticsRenewalRecordsRequest { Outcome = outcome }))
            .IsValid.ShouldBe(valid);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
