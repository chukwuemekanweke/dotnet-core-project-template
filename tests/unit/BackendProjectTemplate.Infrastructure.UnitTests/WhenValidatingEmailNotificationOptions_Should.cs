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

    [Theory]
    [InlineData("http://portal.test/privacy", null)]
    [InlineData("https://user:pass@portal.test/privacy", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData(null, "Support <support@test.local>")]
    [InlineData(null, "not-an-email")]
    public void RejectUnsafeBrandLinks(string? privacyUrl, string? supportEmail)
    {
        var options = CreateOptions(brand: new EmailBrandOptions
        {
            ProductName = "Product",
            BrandMarkText = "P",
            PrivacyUrl = privacyUrl,
            SupportEmail = supportEmail
        });

        Should.Throw<InvalidOperationException>(() => options.Validate());
    }

    [Fact]
    public void RejectCredentialedPortalBaseUrl()
    {
        Should.Throw<InvalidOperationException>(() => CreateOptions("https://user:pass@portal.test").Validate());
    }

    private static EmailNotificationsOptions CreateOptions(
        string userPortalBaseUrl = "https://portal.test",
        bool allowLoopbackHttp = false,
        EmailBrandOptions? brand = null) =>
        new()
        {
            AllowLoopbackHttpPortalUrls = allowLoopbackHttp,
            FromAddress = "no-reply@test.local",
            FromName = "Test",
            UserPortalBaseUrl = userPortalBaseUrl,
            AdminPortalBaseUrl = "https://admin.test",
            Brand = brand ?? new EmailBrandOptions
            {
                ProductName = "Product",
                BrandMarkText = "P",
                SupportEmail = "support@test.local",
                PrivacyUrl = "https://portal.test/privacy"
            }
        };
}
