using BackendProjectTemplate.Consumer.Authentication;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Authentication.EmailConfirmationReminder;

public sealed class When_ValidatingEmailConfirmationReminderOptions_Should
{
    [Fact]
    public void DefaultToNoReminders()
    {
        var options = new EmailConfirmationReminderOptions();

        options.Schedule.ShouldBeEmpty();
        Should.NotThrow(options.Validate);
    }

    [Fact]
    public void AcceptStrictlyIncreasingOffsets()
    {
        var options = new EmailConfirmationReminderOptions { Schedule = [TimeSpan.FromDays(1), TimeSpan.FromDays(3)] };

        Should.NotThrow(options.Validate);
    }

    [Theory]
    [InlineData("0.00:00:00")]
    [InlineData("-1.00:00:00")]
    [InlineData("31.00:00:00")]
    public void RejectOutOfRangeOffset(string offset)
    {
        var options = new EmailConfirmationReminderOptions { Schedule = [TimeSpan.Parse(offset, System.Globalization.CultureInfo.InvariantCulture)] };

        Should.Throw<InvalidOperationException>(options.Validate);
    }

    [Fact]
    public void RejectOffsetsThatAreNotIncreasing()
    {
        var options = new EmailConfirmationReminderOptions { Schedule = [TimeSpan.FromDays(3), TimeSpan.FromDays(1)] };

        Should.Throw<InvalidOperationException>(options.Validate);
    }
}
