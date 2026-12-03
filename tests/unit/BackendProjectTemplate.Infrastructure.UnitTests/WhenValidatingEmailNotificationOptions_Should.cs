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

        Should.Throw<InvalidOperationException>(options.Validate);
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

        Should.Throw<InvalidOperationException>(options.Validate);
    }

    private static EmailNotificationsOptions CreateOptions(string userPortalBaseUrl = "https://portal.test") =>
        new()
        {
            FromAddress = "no-reply@test.local",
            FromName = "Test",
            UserPortalBaseUrl = userPortalBaseUrl,
            AdminPortalBaseUrl = "https://admin.test"
        };
}
