using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Infrastructure.Notifications;
using Shouldly;
using System.Text.RegularExpressions;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed partial class WhenRenderingDefaultEmailCatalog_Should
{
    private const string Otp = "482916";
    private static readonly Guid ExportId = Guid.Parse("019b1a9d-d375-7b64-9f6e-c552521daf7a");
    private static readonly string TemplatesRoot = Path.Combine(AppContext.BaseDirectory, "EmailTemplates", "TemplateSets", "default");

    private static readonly NotificationType[] OtpTypes =
    [
        NotificationType.EmailConfirmationOtp,
        NotificationType.ResetPasswordOtp,
        NotificationType.EmailConfirmationFollowUp
    ];

    public static TheoryData<string> Languages => new() { "en", "fr" };

    [Theory]
    [InlineData("invoice")]
    [InlineData("receipt")]
    public void RenderTheTrustedFinancialDocumentLink(string documentType)
    {
        var documentId = Guid.CreateVersion7();
        var options = CreateOptions(withOptionalBrandValues: false);
        var trusted = EmailPortalLinkResolver.Resolve(
            options, financialDocumentType: documentType, financialDocumentId: documentId);
        var template = SeededTemplates().Single(row => row.Type == NotificationType.SubscriptionInvoice && row.Language == "en");
        var values = SyntheticValues("en");
        values["FinancialDocumentUrl"] = "https://attacker.test/untrusted";

        var rendered = Render(template, trusted, values);

        rendered.HtmlBody.ShouldContain($"href=\"{options.UserPortalBaseUrl.TrimEnd('/')}/billing/{documentType}s/{documentId:D}\"");
        rendered.HtmlBody.ShouldNotContain("attacker.test/untrusted");
    }

    [Fact]
    public void RouteCustomerExportsToTheUserPortalAndAdministrativeExportsToTheAdminPortal()
    {
        var options = CreateOptions(withOptionalBrandValues: false);

        var customer = EmailPortalLinkResolver.Resolve(
            options,
            exportId: ExportId,
            useUserPortalForExport: true);
        var administrative = EmailPortalLinkResolver.Resolve(options, exportId: ExportId);

        customer.Urls["ExportDownloadUrl"].ShouldBe(
            $"{options.UserPortalBaseUrl.TrimEnd('/')}/exports/{ExportId:D}");
        administrative.Urls["ExportDownloadUrl"].ShouldBe(
            $"{options.AdminPortalBaseUrl.TrimEnd('/')}/exports/{ExportId:D}");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void RenderEverySeededTypeFromTheRealTemplates(string language)
    {
        var rows = SeededTemplates().Where(row => row.Language == language).ToList();
        // Every seeded type exists in both languages, so French never relies on the English fallback in practice.
        rows.Select(row => row.Type).ShouldBe(
            SeededTemplates().Where(row => row.Language != language).Select(row => row.Type),
            ignoreOrder: true);
        var trustedValues = EmailPortalLinkResolver.Resolve(
            CreateOptions(withOptionalBrandValues: true),
            exportId: ExportId);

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
        var trustedValues = EmailPortalLinkResolver.Resolve(
            CreateOptions(withOptionalBrandValues: false),
            exportId: ExportId);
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
        var trustedValues = EmailPortalLinkResolver.Resolve(
            CreateOptions(withOptionalBrandValues: true),
            exportId: ExportId);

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

    [Theory]
    [InlineData("en", "Hi,", ">Device<")]
    [InlineData("fr", "Bonjour,", ">Appareil<")]
    public void OmitOptionalRowsAndNameWhenValuesAreMissing(string language, string greeting, string deviceLabel)
    {
        var row = SeededTemplates().Single(row => row.Language == language && row.Type == NotificationType.SignInSuccessful);
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["FirstName"] = string.Empty,
            ["SignedInAtUtc"] = "3 Dec 2026 · 19:45 UTC",
            ["SignInMethod"] = string.Empty,
            ["DeviceDescription"] = string.Empty,
            ["MaskedIpAddress"] = string.Empty
        };

        var result = Render(row, EmailPortalLinkResolver.Resolve(CreateOptions(withOptionalBrandValues: false)), values);

        result.HtmlBody.ShouldContain(greeting);
        result.HtmlBody.ShouldNotContain(deviceLabel);
        result.HtmlBody.ShouldContain("https://portal.test/security?tab=sessions");
    }

    [Theory]
    [InlineData("en", NotificationType.WalletTopUpSucceeded, "Payment provider")]
    [InlineData("fr", NotificationType.WalletTopUpSucceeded, "Prestataire de paiement")]
    [InlineData("en", NotificationType.PaymentFailed, "Payment provider")]
    [InlineData("fr", NotificationType.PaymentFailed, "Prestataire de paiement")]
    public void ShowThePaymentProviderOnlyWhenItIsKnown(string language, NotificationType type, string providerLabel)
    {
        var row = SeededTemplates().Single(row => row.Language == language && row.Type == type);
        var trustedValues = EmailPortalLinkResolver.Resolve(CreateOptions(withOptionalBrandValues: false));
        var values = SyntheticValues(language);

        var withProvider = Render(row, trustedValues, values);
        values["PaymentProvider"] = string.Empty;
        var withoutProvider = Render(row, trustedValues, values);

        withProvider.HtmlBody.ShouldContain($">{providerLabel}<");
        withProvider.HtmlBody.ShouldContain(">Paystack<");
        withProvider.HtmlBody.ShouldContain(">WTX-1C33<");
        withoutProvider.HtmlBody.ShouldNotContain(providerLabel);
        withoutProvider.HtmlBody.ShouldNotContain("Paystack");
        withoutProvider.HtmlBody.ShouldContain(">WTX-1C33<");
    }

    [Theory]
    [InlineData("en", "Please try again.")]
    [InlineData("fr", "Veuillez réessayer.")]
    public void DescribeAFailedPaymentGenericallyWithoutChargeClaims(string language, string safeWording)
    {
        var row = SeededTemplates().Single(row => row.Language == language && row.Type == NotificationType.PaymentFailed);
        var values = SyntheticValues(language);
        values["FailureReason"] = "Do not honour (05)";

        var result = Render(row, EmailPortalLinkResolver.Resolve(CreateOptions(withOptionalBrandValues: false)), values);

        result.HtmlBody.ShouldContain(safeWording);
        result.HtmlBody.ShouldNotContain("honour", Case.Insensitive);
        foreach (var text in new[] { result.HtmlBody, row.Preheader })
        {
            text.ShouldNotContain("charged", Case.Insensitive);
            text.ShouldNotContain("débité", Case.Insensitive);
            text.ShouldNotContain("refund", Case.Insensitive);
            text.ShouldNotContain("rembours", Case.Insensitive);
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void LeaveBalanceAndReceiptsOutOfTheTopUpEmail(string language)
    {
        var row = SeededTemplates().Single(row => row.Language == language && row.Type == NotificationType.WalletTopUpSucceeded);

        var result = Render(row, EmailPortalLinkResolver.Resolve(CreateOptions(withOptionalBrandValues: false)), SyntheticValues(language));

        result.HtmlBody.ShouldNotContain("balance", Case.Insensitive);
        result.HtmlBody.ShouldNotContain("solde", Case.Insensitive);
        result.HtmlBody.ShouldNotContain("receipt", Case.Insensitive);
        result.HtmlBody.ShouldNotContain("reçu", Case.Insensitive);
        result.HtmlBody.ShouldContain("https://portal.test/dashboard");
    }

    private static Dictionary<string, string> SyntheticValues(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = language == "fr" ? "Élodie <b>" : "Ada <b>",
            ["OtpCode"] = Otp,
            ["OtpExpiresAtUtc"] = language == "fr" ? "3 déc. 2026 · 19:45 UTC" : "3 Dec 2026 · 19:45 UTC",
            ["SignedInAtUtc"] = language == "fr" ? "3 déc. 2026 · 19:45 UTC" : "3 Dec 2026 · 19:45 UTC",
            ["SignInMethod"] = language == "fr" ? "Clé d’accès" : "Passkey",
            ["MaskedIpAddress"] = "192.0.x.x",
            ["DeviceDescription"] = language == "fr" ? "Chrome sur macOS" : "Chrome on macOS",
            ["ChangedAtUtc"] = language == "fr" ? "3 déc. 2026 · 19:45 UTC" : "3 Dec 2026 · 19:45 UTC",
            ["Heading"] = "Heading",
            ["ChangeSummary"] = "Summary.",
            ["ChangeTitle"] = language == "fr" ? "Mot de passe modifié" : "Password changed",
            ["ChangeDescription"] = language == "fr" ? "Le mot de passe de votre compte a été modifié." : "The password for your account was changed.",
            ["LockedUntilUtc"] = language == "fr" ? "3 déc. 2026 · 19:45 UTC" : "3 Dec 2026 · 19:45 UTC",
            ["InvoiceNumber"] = "INV-SYNTHETIC-001",
            ["InvoiceDate"] = language == "fr" ? "3 déc. 2026" : "3 Dec 2026",
            ["AmountDue"] = language == "fr" ? "1 234,50" : "1,234.50",
            ["Currency"] = "EUR",
            ["PeriodEnd"] = language == "fr" ? "3 déc. 2026" : "3 Dec 2026",
            ["PeriodStart"] = language == "fr" ? "3 nov. 2026" : "3 Nov 2026",
            ["PlanName"] = "Premium",
            ["PlanSummary"] = language == "fr" ? "Premium · mensuel" : "Premium · monthly",
            ["AutoRenew"] = language == "fr" ? "Activé" : "On",
            ["StartsAt"] = language == "fr" ? "3 nov. 2026" : "3 Nov 2026",
            ["EndsAt"] = language == "fr" ? "3 déc. 2026" : "3 Dec 2026",
            ["IsTrial"] = string.Empty,
            ["AccessEndsAt"] = language == "fr" ? "3 déc. 2026" : "3 Dec 2026",
            ["RenewsAt"] = language == "fr" ? "3 déc. 2026" : "3 Dec 2026",
            ["RenewalAmount"] = language == "fr" ? "NGN 15 000,00" : "NGN 15,000.00",
            ["IsWalletTopUp"] = "true",
            ["Amount"] = language == "fr" ? "NGN 10 000,00" : "NGN 10,000.00",
            ["MerchantReference"] = "WTX-1C33",
            ["PaymentProvider"] = "Paystack",
            ["AmountCredited"] = language == "fr" ? "NGN 20 000,00" : "NGN 20,000.00",
            ["CreditedAt"] = language == "fr" ? "3 déc. 2026 · 19:45 UTC" : "3 Dec 2026 · 19:45 UTC",
            ["ExportLabel"] = language == "fr" ? "journaux d’audit administratif" : "administrative audit logs",
            ["FileName"] = "administrative-audit-2026-12-03.csv",
            ["FileFormat"] = "CSV",
            ["RecordCount"] = "12,345",
            ["GeneratedAt"] = language == "fr" ? "3 déc. 2026 · 19:45 UTC" : "3 Dec 2026 · 19:45 UTC",
            ["ExpiresAt"] = language == "fr" ? "10 déc. 2026 · 19:45 UTC" : "10 Dec 2026 · 19:45 UTC",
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
