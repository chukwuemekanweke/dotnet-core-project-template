using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Infrastructure.Notifications;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed class WhenRenderingEmailTemplate_Should
{
    private static readonly EmailPortalLinks PortalLinks = new(
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DashboardUrl"] = "https://portal.test/dashboard"
        },
        new HashSet<string>(StringComparer.Ordinal)
        {
            "https://portal.test/dashboard"
        });

    [Fact]
    public void EncodeTextAndKeepTrustedTemplateMarkup()
    {
        var result = Render(
            "Hello {{:FirstName:}}",
            "<p>Hello {{:FirstName:}}</p><a href=\"{{:url:DashboardUrl:}}\">Open</a>",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["FirstName"] = "<img src=x onerror=alert(1)>"
            });

        result.Subject.ShouldBe("Hello <img src=x onerror=alert(1)>");
        result.HtmlBody.ShouldContain("Hello &lt;img src=x onerror=alert(1)&gt;");
        result.HtmlBody.ShouldNotContain("<img");
        result.HtmlBody.ShouldContain("href=\"https://portal.test/dashboard\"");
    }

    [Fact]
    public void PreferBackendOwnedPortalUrlOverPayloadValue()
    {
        var result = Render(
            "Welcome",
            "<a href=\"{{:url:DashboardUrl:}}\">Open</a>",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["DashboardUrl"] = "https://attacker.test/steal"
            });

        result.HtmlBody.ShouldContain("https://portal.test/dashboard");
        result.HtmlBody.ShouldNotContain("attacker.test");
    }

    [Fact]
    public void RejectNonAllowlistedUrl()
    {
        var exception = Should.Throw<NotificationConfigurationException>(() => Render(
            "Welcome",
            "<a href=\"{{:url:CallbackUrl:}}\">Open</a>",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["CallbackUrl"] = "https://attacker.test/steal"
            }));

        exception.Message.ShouldContain("unsafe or non-allowlisted URL key 'CallbackUrl'");
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==")]
    [InlineData("http://portal.test/dashboard")]
    [InlineData("https://user:pass@portal.test/dashboard")]
    public void RejectUnsafeUrlSchemesAndCredentials(string url)
    {
        var exception = Should.Throw<NotificationConfigurationException>(() => Render(
            "Welcome",
            "<a href=\"{{:url:ActionUrl:}}\">Open</a>",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ActionUrl"] = url
            }));

        exception.Message.ShouldContain("ActionUrl");
        exception.Message.ShouldNotContain(url);
    }

    [Fact]
    public void EncodeAttributeBreakingQuotesAndScriptContent()
    {
        var result = Render(
            "Welcome",
            "<td title=\"{{:FirstName:}}\">{{:FirstName:}}</td>",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["FirstName"] = "\" onmouseover=\"alert(1)\" '<script>alert(2)</script>"
            });

        result.HtmlBody.ShouldNotContain("\" onmouseover");
        result.HtmlBody.ShouldNotContain("<script>");
        result.HtmlBody.ShouldContain("&quot; onmouseover=&quot;alert(1)&quot; &#39;&lt;script&gt;");
    }

    [Fact]
    public void RejectHeaderInjectionFromSubjectValue()
    {
        var exception = Should.Throw<NotificationConfigurationException>(() => Render(
            "Hello {{:FirstName:}}",
            "<p>Hello</p>",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["FirstName"] = "Ada\r\nBcc: attacker@test.local"
            }));

        exception.Message.ShouldContain("renders a carriage return or line feed");
    }

    [Fact]
    public void RemoveEmptyOptionalBlocks()
    {
        var result = Render(
            "Welcome",
            "<p>Required</p>{{?PostalAddress}}<p>{{:PostalAddress:}}</p>{{/PostalAddress}}",
            new Dictionary<string, string>(StringComparer.Ordinal));

        result.HtmlBody.ShouldContain("<p>Required</p>");
        result.HtmlBody.ShouldNotContain("PostalAddress");
    }

    [Fact]
    public void RenderPayloadValuesThatLookLikeTemplateTokens()
    {
        var result = Render(
            "Hello {{:FirstName:}}",
            "<p>Hello {{:FirstName:}}</p>",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["FirstName"] = "{{:OtpCode:}} {{?x}} :}}"
            });

        result.Subject.ShouldBe("Hello {{:OtpCode:}} {{?x}} :}}");
        result.HtmlBody.ShouldContain("<p>Hello {{:OtpCode:}} {{?x}} :}}</p>");
    }

    [Fact]
    public void OmitPreheaderBlockWhenTemplateHasNoPreheader()
    {
        var result = EmailTemplateRenderer.Render(
            NotificationType.AccountCreated,
            "Welcome",
            string.Empty,
            "<p>Hello</p>",
            "<html><body>{{?Preheader}}<div>{{:Preheader:}}</div>{{/Preheader}}{{:raw:BodyHtml:}}</body></html>",
            new Dictionary<string, string>(StringComparer.Ordinal),
            PortalLinks,
            "en");

        result.HtmlBody.ShouldBe("<html><body><p>Hello</p></body></html>");
    }

    [Theory]
    [InlineData("Ada", "<p>Hi Ada,</p>")]
    [InlineData("", "<p>Hi,</p>")]
    public void RenderInvertedBlockOnlyWhenValueIsAbsent(string firstName, string expected)
    {
        var result = Render(
            "Welcome",
            "<p>{{?FirstName}}Hi {{:FirstName:}},{{/FirstName}}{{^FirstName}}Hi,{{/FirstName}}</p>",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["FirstName"] = firstName
            });

        result.HtmlBody.ShouldContain(expected);
    }

    [Fact]
    public void ProducePlainTextAndStableSha256Version()
    {
        var first = Render("Welcome", "<p>Hello</p>", new Dictionary<string, string>(StringComparer.Ordinal));
        var second = Render("Welcome", "<p>Hello</p>", new Dictionary<string, string>(StringComparer.Ordinal));
        var changed = Render("Welcome", "<p>Changed</p>", new Dictionary<string, string>(StringComparer.Ordinal));

        first.TextBody.ShouldContain("Welcome");
        first.TextBody.ShouldContain("Hello");
        first.TextBody.ShouldNotContain("<p>");
        first.TemplateVersion.Length.ShouldBe(64);
        first.TemplateVersion.ShouldBe(second.TemplateVersion);
        first.TemplateVersion.ShouldNotBe(changed.TemplateVersion);
    }

    private static EmailTemplateRenderResult Render(
        string subject,
        string body,
        IReadOnlyDictionary<string, string> values) =>
        EmailTemplateRenderer.Render(
            NotificationType.AccountCreated,
            subject,
            subject,
            body,
            "<html><body>{{:raw:BodyHtml:}}</body></html>",
            values,
            PortalLinks,
            "en");
}
