using BackendProjectTemplate.Consumer.Subscriptions;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Subscriptions.Notifications;

public sealed class When_ConfiguringUpcomingRenewalNotice_Should
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ScheduleNothingUntilALeadTimeIsConfigured()
    {
        var options = new UpcomingRenewalNoticeOptions();

        options.Validate();
        options.GetNoticeTime(Now.AddDays(30), Now).ShouldBeNull();
    }

    [Fact]
    public void ScheduleTheNoticeAheadOfTheRenewalButNeverInThePast()
    {
        var options = new UpcomingRenewalNoticeOptions { LeadTime = TimeSpan.FromDays(7) };

        options.GetNoticeTime(Now.AddDays(30), Now).ShouldBe(Now.AddDays(23));
        options.GetNoticeTime(Now.AddDays(5), Now).ShouldBeNull();
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-1.00:00:00")]
    [InlineData("61.00:00:00")]
    public void RejectUnreasonableLeadTimes(string leadTime)
    {
        var options = new UpcomingRenewalNoticeOptions { LeadTime = TimeSpan.Parse(leadTime, System.Globalization.CultureInfo.InvariantCulture) };

        Should.Throw<InvalidOperationException>(options.Validate);
    }
}
