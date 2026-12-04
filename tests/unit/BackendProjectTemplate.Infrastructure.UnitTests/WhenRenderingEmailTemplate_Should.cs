using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Infrastructure.Notifications;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed class WhenRenderingEmailTemplate_Should
{
    private const string BaseTemplate = "<html><body>{{:BodyHtml:}}</body></html>";

    private static readonly EmailTrustedValues TrustedValues = new(
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ProductName"] = "Product",
            ["SupportEmail"] = string.Empty
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DashboardUrl"] = "https://portal.test/dashboard",
            ["PrivacyUrl"] = string.Empty
        });

    [Fact]
    public void EncodeTextAndKeepTrustedTemplateMarkup()
    {
        var result = Render(
            "Hello {{:FirstName:}}",
            "<p>Hello {{:FirstName:}}</p><a href=\"{{:url:DashboardUrl:}}\">Open</a>",
            Values(("FirstName", "<img src=x onerror=alert(1)>")));

        result.Subject.ShouldBe("Hello <img src=x onerror=alert(1)>");
        result.HtmlBody.ShouldBe(
            "<html><body><p>Hello &lt;img src=x onerror=alert(1)&gt;</p><a href=\"https://portal.test/dashboard\">Open</a></body></html>");
    }

    [Fact]
    public void EncodeAttributeBreakingQuotesAndScriptContent()
    {
        var result = Render(
            "Welcome",
            "<td title=\"{{:FirstName:}}\">{{:FirstName:}}</td>",
            Values(("FirstName", "\" onmouseover=\"alert(1)\" '<script>alert(2)</script>")));

        result.HtmlBody.ShouldNotContain("\" onmouseover");
        result.HtmlBody.ShouldNotContain("<script>");
        result.HtmlBody.ShouldContain("&quot; onmouseover=&quot;alert(1)&quot; &#39;&lt;script&gt;");
    }

    [Fact]
    public void ResolveUrlPlaceholdersOnlyFromTrustedValues()
    {
        var result = Render(
            "Welcome",
            "<a href=\"{{:url:DashboardUrl:}}\">{{:DashboardUrl:}}</a>",
            Values(("DashboardUrl", "https://attacker.test/steal")));

        result.HtmlBody.ShouldContain("href=\"https://portal.test/dashboard\"");
        result.HtmlBody.ShouldNotContain("attacker.test");
    }

    [Theory]
    [InlineData("CallbackUrl", "https://attacker.test/steal")]
    [InlineData("CallbackUrl", "javascript:alert(1)")]
    [InlineData("PrivacyUrl", "https://attacker.test/privacy")]
    public void RejectUrlPlaceholderThatIsNotAConfiguredBackendUrl(string key, string payloadValue)
    {
        var exception = Should.Throw<NotificationConfigurationException>(() => Render(
            "Welcome",
            $"<a href=\"{{{{:url:{key}:}}}}\">Open</a>",
            Values((key, payloadValue))));

        exception.Message.ShouldContain($"requires value '{key}'");
        exception.Message.ShouldNotContain(payloadValue);
    }

    [Fact]
    public void KeepOptionalBackendBlocksClosedEvenWhenPayloadSuppliesTheKey()
    {
        var result = Render(
            "Welcome",
            "<p>Body</p>{{?SupportEmail}}<p>{{:SupportEmail:}}</p>{{/SupportEmail}}{{?PrivacyUrl}}<a href=\"{{:url:PrivacyUrl:}}\">Privacy</a>{{/PrivacyUrl}}",
            Values(("SupportEmail", "attacker@test.local"), ("PrivacyUrl", "https://attacker.test")));

        result.HtmlBody.ShouldBe("<html><body><p>Body</p></body></html>");
    }

    [Fact]
    public void RejectLineBreaksInRenderedSubject()
    {
        var exception = Should.Throw<NotificationConfigurationException>(() => Render(
            "Hello {{:FirstName:}}",
            "<p>Hello</p>",
            Values(("FirstName", "Ada\r\nBcc: attacker@test.local"))));

        exception.Message.ShouldContain("renders a carriage return or line feed");
    }

    [Fact]
    public void RejectUrlPlaceholdersInSubject()
    {
        Should.Throw<NotificationConfigurationException>(() => Render(
                "Open {{:url:DashboardUrl:}}",
                "<p>Hello</p>",
                Values()))
            .Message.ShouldContain("cannot use URL placeholder 'DashboardUrl'");
    }

    [Fact]
    public void LeaveTokenLikePayloadValuesLiteral()
    {
        var result = Render(
            "Hello {{:FirstName:}}",
            "<p>Hello {{:FirstName:}}</p>",
            Values(("FirstName", "{{:OtpCode:}} {{?x}} {{:BodyHtml:}} :}}"), ("OtpCode", "123456")));

        result.Subject.ShouldBe("Hello {{:OtpCode:}} {{?x}} {{:BodyHtml:}} :}}");
        result.HtmlBody.ShouldBe("<html><body><p>Hello {{:OtpCode:}} {{?x}} {{:BodyHtml:}} :}}</p></body></html>");
        result.HtmlBody.ShouldNotContain("123456");
    }

    [Fact]
    public void InsertBodyOnlyAtTheBaseMarkerWhichPayloadCannotOverride()
    {
        var result = EmailTemplateRenderer.Render(
            NotificationType.AccountCreated,
            "Welcome",
            string.Empty,
            "<p>{{:FirstName:}}</p>",
            "<title>{{:Subject:}}</title><main>{{:BodyHtml:}}</main><footer>{{:ProductName:}}</footer>",
            Values(("BodyHtml", "<script>alert(1)</script>"), ("FirstName", "{{:ProductName:}}")),
            TrustedValues,
            "en");

        result.HtmlBody.ShouldBe("<title>Welcome</title><main><p>{{:ProductName:}}</p></main><footer>Product</footer>");
    }

    [Fact]
    public void RejectBodyMarkerOutsideTheBaseTemplate()
    {
        Should.Throw<NotificationConfigurationException>(() => Render(
                "Welcome",
                "<p>{{:BodyHtml:}}</p>",
                Values(("BodyHtml", "<script>alert(1)</script>"))))
            .Message.ShouldContain("requires value 'BodyHtml'");
    }

    [Theory]
    [InlineData("<main></main>")]
    [InlineData("<main>{{:BodyHtml:}}</main>{{:BodyHtml:}}")]
    public void RequireExactlyOneBodyMarkerInBaseTemplate(string baseTemplate)
    {
        Should.Throw<NotificationConfigurationException>(() => EmailTemplateRenderer.Render(
                NotificationType.AccountCreated,
                "Welcome",
                string.Empty,
                "<p>Hello</p>",
                baseTemplate,
                Values(),
                TrustedValues,
                "en"))
            .Message.ShouldContain("exactly once");
    }

    [Theory]
    [InlineData("<p>{{:text:FirstName:}}</p>")]
    [InlineData("<p>{{:raw:FirstName:}}</p>")]
    [InlineData("<p>{{:FirstName}}</p>")]
    [InlineData("<p>{{?FirstName}}Hi{{/LastName}}</p>")]
    [InlineData("<p>{{?FirstName}}Hi</p>")]
    public void RejectMalformedOrUnsupportedSyntaxInRenderedSections(string bodyTemplate)
    {
        Should.Throw<NotificationConfigurationException>(() => Render(
                "Welcome",
                bodyTemplate,
                Values(("FirstName", "Ada"))))
            .Message.ShouldContain("malformed placeholder or block");
    }

    [Fact]
    public void RequireValuesForRenderedPlaceholders()
    {
        Should.Throw<NotificationConfigurationException>(() => Render("Welcome", "<p>{{:LockedUntilUtc:}}</p>", Values()))
            .Message.ShouldContain("requires value 'LockedUntilUtc'");
    }

    [Theory]
    [InlineData("Ada", "<p>Hi Ada,</p>")]
    [InlineData("", "<p>Hi,</p>")]
    public void RenderOptionalAndInvertedBlocks(string firstName, string expected)
    {
        var result = Render(
            "Welcome",
            "<p>{{?FirstName}}Hi {{:FirstName:}},{{/FirstName}}{{^FirstName}}Hi,{{/FirstName}}</p>",
            Values(("FirstName", firstName)));

        result.HtmlBody.ShouldBe($"<html><body>{expected}</body></html>");
    }

    [Fact]
    public void OmitPreheaderBlockWhenTemplateHasNoPreheader()
    {
        var result = EmailTemplateRenderer.Render(
            NotificationType.AccountCreated,
            "Welcome",
            string.Empty,
            "<p>Hello</p>",
            "<html><body>{{?Preheader}}<div>{{:Preheader:}}</div>{{/Preheader}}{{:BodyHtml:}}</body></html>",
            Values(),
            TrustedValues,
            "en");

        result.HtmlBody.ShouldBe("<html><body><p>Hello</p></body></html>");
    }

    private static Dictionary<string, string> Values(params (string Key, string Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value, StringComparer.Ordinal);

    private static EmailTemplateRenderResult Render(
        string subject,
        string body,
        IReadOnlyDictionary<string, string> values) =>
        EmailTemplateRenderer.Render(
            NotificationType.AccountCreated,
            subject,
            subject,
            body,
            BaseTemplate,
            values,
            TrustedValues,
            "en");
}
