using BackendProjectTemplate.Consumer.Subscriptions;
using Microsoft.Extensions.Configuration;
using Shouldly;
using System.Text;

namespace BackendProjectTemplate.Consumer.UnitTests.Subscriptions.Notifications;

public sealed class When_ConfiguringUpcomingRenewalNotice_Should
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SendTheNoticeThreeDaysAheadByDefault()
    {
        var options = new UpcomingRenewalNoticeOptions();

        options.Validate();
        options.LeadTime.ShouldBe(TimeSpan.FromDays(3));
        options.GetNoticeTime(Now.AddDays(30), Now).ShouldBe(Now.AddDays(27));
    }

    [Fact]
    public void ShipTheThreeDayDefaultInTheConsumerConfiguration()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();

        Bind(configuration).LeadTime.ShouldBe(TimeSpan.FromDays(3));
    }

    [Fact]
    public void KeepTheDefaultWhenTheSectionIsAbsent()
    {
        Bind(new ConfigurationBuilder().Build()).LeadTime.ShouldBe(TimeSpan.FromDays(3));
    }

    [Fact]
    public void LetADeploymentOverrideTheLeadTime()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"{UpcomingRenewalNoticeOptions.SectionName}:LeadTime"] = "7.00:00:00" })
            .Build();

        var options = Bind(configuration);

        options.LeadTime.ShouldBe(TimeSpan.FromDays(7));
        options.GetNoticeTime(Now.AddDays(30), Now).ShouldBe(Now.AddDays(23));
    }

    [Theory]
    [InlineData("""{ "Subscriptions": { "UpcomingRenewalNotice": { "LeadTime": null } } }""")]
    [InlineData("""{ "Subscriptions": { "UpcomingRenewalNotice": { "LeadTime": "" } } }""")]
    public void LetADeploymentDisableTheNoticeWithAnEmptyLeadTime(string overrideJson)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"{UpcomingRenewalNoticeOptions.SectionName}:LeadTime"] = "3.00:00:00" })
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(overrideJson)))
            .Build();

        var options = Bind(configuration);

        options.Validate();
        options.LeadTime.ShouldBeNull();
        options.GetNoticeTime(Now.AddDays(30), Now).ShouldBeNull();
    }

    // A 3-day lead time against periods of different lengths, each starting now.
    [Theory]
    [InlineData(30, 27)]
    [InlineData(7, 4)]
    [InlineData(4, 1)]
    public void ScheduleTheNoticeWhenTheWholeLeadTimeFitsInThePeriod(int periodDays, int expectedNoticeAfterDays)
    {
        new UpcomingRenewalNoticeOptions().GetNoticeTime(Now.AddDays(periodDays), Now).ShouldBe(Now.AddDays(expectedNoticeAfterDays));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(2)]
    [InlineData(1)]
    [InlineData(0)]
    [InlineData(-1)]
    public void ScheduleNothingWhenThePeriodIsNoLongerThanTheLeadTime(int periodDays)
    {
        new UpcomingRenewalNoticeOptions().GetNoticeTime(Now.AddDays(periodDays), Now).ShouldBeNull();
    }

    [Fact]
    public void NeverScheduleTheNoticeInThePastWhenARenewalIsFulfilledLate()
    {
        // The renewed period started two days ago and ends in 28 days: still a normal, future notice.
        new UpcomingRenewalNoticeOptions().GetNoticeTime(Now.AddDays(28), Now).ShouldBe(Now.AddDays(25));
        // Fulfilled so late that fewer than three days remain: no notice rather than a historical one.
        new UpcomingRenewalNoticeOptions().GetNoticeTime(Now.AddDays(3).AddMinutes(-1), Now).ShouldBeNull();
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

    private static UpcomingRenewalNoticeOptions Bind(IConfiguration configuration) =>
        configuration.GetSection(UpcomingRenewalNoticeOptions.SectionName).Get<UpcomingRenewalNoticeOptions>()
            ?? new UpcomingRenewalNoticeOptions();
}
