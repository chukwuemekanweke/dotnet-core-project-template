using BackendProjectTemplate.Infrastructure.Notifications;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed class WhenValidatingEmailNotificationOptions_Should
{
    [Fact]
    public void AcceptHttpsPortalAndSafeBrandConfiguration()
    {
        CreateOptions().Validate();
    }

    [Theory]
    [InlineData("http://portal.test")]
    [InlineData("https://portal.test?redirect=https://attacker.test")]
    [InlineData("https://portal.test#fragment")]
    public void RejectUnsafeUserPortalBaseUrl(string baseUrl)
    {
        var options = CreateOptions(baseUrl);

        Should.Throw<InvalidOperationException>(() => options.Validate());
    }

    [Fact]
    public void AllowLoopbackHttpOnlyWhenExplicitlyEnabledInDevelopment()
    {
        var options = CreateOptions("http://localhost:3000", allowLoopbackHttp: true);

        Should.NotThrow(() => options.Validate(isDevelopment: true));
        Should.Throw<InvalidOperationException>(() => options.Validate(isDevelopment: false));
        Should.Throw<InvalidOperationException>(() => CreateOptions("http://localhost:3000").Validate(isDevelopment: true));
    }

    [Fact]
    public void RejectNonLoopbackHttpEvenWhenLoopbackExceptionIsEnabled()
    {
        var options = CreateOptions("http://portal.test", allowLoopbackHttp: true);

        Should.Throw<InvalidOperationException>(() => options.Validate(isDevelopment: true));
    }

    [Fact]
    public void RejectPathTraversalBrandKey()
    {
        var options = CreateOptions();
        options.Brands["../other"] = new EmailBrandOptions
        {
            ProductName = "Other",
            BrandMarkText = "O"
        };

        Should.Throw<InvalidOperationException>(() => options.Validate());
    }

    private static EmailNotificationsOptions CreateOptions(
        string userPortalBaseUrl = "https://portal.test",
        bool allowLoopbackHttp = false) =>
        new()
        {
            AllowLoopbackHttpPortalUrls = allowLoopbackHttp,
            FromAddress = "no-reply@test.local",
            FromName = "Test",
            UserPortalBaseUrl = userPortalBaseUrl,
            AdminPortalBaseUrl = "https://admin.test"
        };
}
