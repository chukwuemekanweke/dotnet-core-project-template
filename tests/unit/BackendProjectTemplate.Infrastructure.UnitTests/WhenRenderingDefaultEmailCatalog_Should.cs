using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Infrastructure.Notifications;
using Shouldly;
using System.Text.RegularExpressions;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed partial class WhenRenderingDefaultEmailCatalog_Should
{
    private const string Otp = "482916";
    private static readonly string TemplatesRoot = Path.Combine(AppContext.BaseDirectory, "EmailTemplates", "TemplateSets", "default");

    private static readonly NotificationType[] OtpTypes =
    [
        NotificationType.EmailConfirmationOtp,
        NotificationType.ResetPasswordOtp,
        NotificationType.EmailConfirmationFollowUp
    ];

    public static TheoryData<string> Languages => new() { "en", "fr" };

    [Theory]
    [MemberData(nameof(Languages))]
    public void RenderEverySeededTypeFromTheRealTemplates(string language)
    {
        var rows = SeededTemplates().Where(row => row.Language == language).ToList();
        // Every seeded type exists in both languages, so French never relies on the English fallback in practice.
        rows.Select(row => row.Type).ShouldBe(
            SeededTemplates().Where(row => row.Language != language).Select(row => row.Type),
            ignoreOrder: true);
        var trustedValues = EmailPortalLinkResolver.Resolve(CreateOptions(withOptionalBrandValues: true));

        foreach (var row in rows)
        {
            var result = Render(row, trustedValues, SyntheticValues(language));

            result.HtmlBody.ShouldStartWith("<!doctype html>");
            result.HtmlBody.ShouldContain($"lang=\"{language}\"");
            result.HtmlBody.ShouldNotContain("{{");
            result.HtmlBody.ShouldNotContain(":}}");
            result.Subject.ShouldNotBeNullOrWhiteSpace();
            row.Preheader.ShouldNotBeNullOrWhiteSpace();
            result.HtmlBody.ShouldContain("mso-hide:all");
            result.HtmlBody.ShouldContain("Synthetic &amp; Product");
            result.HtmlBody.ShouldNotContain("<b>");
            result.HtmlBody.ShouldContain("href=\"mailto:support@test.local\"");
            result.HtmlBody.ShouldContain("href=\"https://portal.test/privacy\"");
            result.HtmlBody.ShouldContain("1 Test Street");
            result.HtmlBody.ShouldNotContain("<script", Case.Insensitive);
            result.HtmlBody.ShouldNotContain("attacker.test");
            result.HtmlBody.ShouldNotContain("{{:ProductName:}}");
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void OmitOptionalBrandFooterWhenNotConfigured(string language)
    {
        var trustedValues = EmailPortalLinkResolver.Resolve(CreateOptions(withOptionalBrandValues: false));
        var values = SyntheticValues(language);
        values["SupportEmail"] = "attacker@test.local";
        values["PrivacyUrl"] = "https://attacker.test/privacy";

        foreach (var row in SeededTemplates().Where(row => row.Language == language))
        {
            var result = Render(row, trustedValues, values);

            result.HtmlBody.ShouldNotContain("mailto:");
            result.HtmlBody.ShouldNotContain("attacker");
            result.HtmlBody.ShouldNotContain("1 Test Street");
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void KeepOtpOutOfSubjectsPreheadersAndLinks(string language)
    {
        var trustedValues = EmailPortalLinkResolver.Resolve(CreateOptions(withOptionalBrandValues: true));

        foreach (var row in SeededTemplates().Where(row => row.Language == language))
        {
            row.Subject.ShouldNotContain("OtpCode");
            row.Preheader.ShouldNotContain("OtpCode");

            var result = Render(row, trustedValues, SyntheticValues(language));

            result.Subject.ShouldNotContain(Otp);
            Regex.Matches(result.HtmlBody, @"href=""[^""]*""").ShouldAllBe(link => !link.Value.Contains(Otp));
            var expectedOccurrences = OtpTypes.Contains(row.Type) ? 1 : 0;
            Regex.Matches(result.HtmlBody, Otp).Count.ShouldBe(expectedOccurrences, $"{row.Type} {language}");
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void KeepTextPlaceholdersOutOfExecutableStyleAndAttributeContexts(string language)
    {
        foreach (var file in Directory.GetFiles(Path.Combine(TemplatesRoot, language), "*.html", SearchOption.AllDirectories))
        {
            var template = File.ReadAllText(file);

            template.ShouldNotContain("<script", Case.Insensitive, file);
            StyleRegex().Match(template).Value.ShouldNotContain("{{", customMessage: file);
            foreach (Match tag in TagRegex().Matches(template))
            {
                // Inside markup, only quoted URL attributes and the trusted language code may use placeholders.
                var placeholders = Regex.Matches(tag.Value, @"\{\{[^}]*\}\}").Select(match => match.Value);
                foreach (var placeholder in placeholders)
                {
                    var allowed = placeholder == "{{:LanguageCode:}}"
                        ? tag.Value.Contains("lang=\"{{:LanguageCode:}}\"", StringComparison.Ordinal)
                        : placeholder.StartsWith("{{:url:", StringComparison.Ordinal) &&
                          tag.Value.Contains($"href=\"{placeholder}\"", StringComparison.Ordinal);
                    allowed.ShouldBeTrue($"{placeholder} in {Path.GetFileName(file)}");
                }
            }
        }
    }

    private static EmailTemplateRenderResult Render(
        SeededTemplate row,
        EmailTrustedValues trustedValues,
        IReadOnlyDictionary<string, string> values)
    {
        var languageRoot = Path.Combine(TemplatesRoot, row.Language);
        return EmailTemplateRenderer.Render(
            row.Type,
            row.Subject,
            row.Preheader,
            File.ReadAllText(Path.Combine(languageRoot, "NotificationTypes", row.TemplateFileName)),
            File.ReadAllText(Path.Combine(languageRoot, "BaseTemplate.html")),
            values,
            trustedValues,
            row.Language);
    }

    private static IReadOnlyList<SeededTemplate> SeededTemplates()
    {
        var script = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Scripts",
            "PostDeploy",
            "0001.template-seeder.postdeploy.sql"));
        var rows = SeedRowRegex().Matches(script)
            .Select(match => new SeededTemplate(
                (NotificationType)int.Parse(match.Groups["type"].Value),
                match.Groups["language"].Value,
                Unquote(match.Groups["subject"].Value),
                Unquote(match.Groups["preheader"].Value),
                match.Groups["file"].Value))
            .ToList();
        rows.ShouldNotBeEmpty();
        return rows;
    }

    private static string Unquote(string value) => value.Replace("''", "'", StringComparison.Ordinal);

    private static EmailNotificationsOptions CreateOptions(bool withOptionalBrandValues) =>
        new()
        {
            UserPortalBaseUrl = "https://portal.test",
            AdminPortalBaseUrl = "https://admin.test",
            Brand = withOptionalBrandValues
                ? new EmailBrandOptions
                {
                    ProductName = "Synthetic & Product",
                    BrandMarkText = "SP",
                    SupportEmail = "support@test.local",
                    OrganizationName = "Synthetic Organization",
                    PostalAddress = "1 Test Street",
                    PrivacyUrl = "https://portal.test/privacy"
                }
                : new EmailBrandOptions { ProductName = "Synthetic & Product", BrandMarkText = "SP" }
        };

    private static Dictionary<string, string> SyntheticValues(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = language == "fr" ? "Élodie <b>" : "Ada <b>",
            ["OtpCode"] = Otp,
            ["OtpExpiresAtUtc"] = language == "fr" ? "3 déc. 2026 · 19:45 UTC" : "3 Dec 2026 · 19:45 UTC",
            ["IpAddress"] = "192.0.2.42",
            ["UserAgent"] = "Synthetic Browser 1.0",
            ["LockedUntilUtc"] = language == "fr" ? "3 déc. 2026 · 19:45 UTC" : "3 Dec 2026 · 19:45 UTC",
            ["InvoiceNumber"] = "INV-SYNTHETIC-001",
            ["InvoiceDate"] = language == "fr" ? "3 déc. 2026" : "3 Dec 2026",
            ["AmountDue"] = language == "fr" ? "1 234,50" : "1,234.50",
            ["Currency"] = "EUR",
            ["PeriodEnd"] = language == "fr" ? "3 déc. 2026" : "3 Dec 2026",
            ["DashboardUrl"] = "https://attacker.test/dashboard",
            ["ProductName"] = "{{:OtpCode:}}"
        };

    [GeneratedRegex(@"\((?<type>\d+), '(?<language>en|fr)', '(?:[^']|'')*', '(?<subject>(?:[^']|'')*)', '(?<preheader>(?:[^']|'')*)', '(?<file>[A-Za-z]+\.html)'\)")]
    private static partial Regex SeedRowRegex();

    [GeneratedRegex(@"<style\b.*?</style>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex StyleRegex();

    [GeneratedRegex(@"<[A-Za-z][^>]*>")]
    private static partial Regex TagRegex();

    private sealed record SeededTemplate(
        NotificationType Type,
        string Language,
        string Subject,
        string Preheader,
        string TemplateFileName);
}
