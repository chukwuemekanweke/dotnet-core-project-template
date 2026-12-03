using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Infrastructure.Notifications;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed class WhenRenderingDefaultEmailCatalog_Should
{
    private static readonly IReadOnlyDictionary<NotificationType, string> TemplateFiles =
        new Dictionary<NotificationType, string>
        {
            [NotificationType.AccountCreated] = "AccountCreated.html",
            [NotificationType.EmailConfirmationOtp] = "ConfirmEmail.html",
            [NotificationType.ResetPasswordOtp] = "ResetPassword.html",
            [NotificationType.PasswordResetSuccessful] = "PasswordResetSuccessful.html",
            [NotificationType.EmailConfirmationFollowUp] = "EmailConfirmationFollowUp.html",
            [NotificationType.SignInSuccessful] = "SignInSuccessful.html",
            [NotificationType.AccountLocked] = "AccountLocked.html",
            [NotificationType.TrialExpired] = "TrialExpired.html",
            [NotificationType.SubscriptionCancelled] = "CancelledSubscription.html",
            [NotificationType.SubscriptionInvoice] = "Invoice.html",
            [NotificationType.SubscriptionRenewalReminder] = "SubscriptionRenewalReminder.html"
        };

    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    public void RenderEveryPersistedTypeWithSyntheticData(string language)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "EmailTemplates", "TemplateSets", "default", language);
        var baseTemplate = File.ReadAllText(Path.Combine(root, "BaseTemplate.html"));
        var options = new EmailNotificationsOptions
        {
            UserPortalBaseUrl = "https://portal.test",
            AdminPortalBaseUrl = "https://admin.test",
            Brands = new Dictionary<string, EmailBrandOptions>(StringComparer.OrdinalIgnoreCase)
            {
                ["default"] = new()
                {
                    ProductName = "Synthetic Product",
                    BrandMarkText = "SP",
                    SupportEmail = "support@test.local",
                    OrganizationName = "Synthetic Organization",
                    PostalAddress = "1 Test Street",
                    PrivacyUrl = "https://portal.test/privacy"
                }
            }
        };
        var portalLinks = EmailPortalLinkResolver.Resolve(options, options.ResolveBrand("default"));
        var values = CreateSyntheticValues(language);

        foreach (var (notificationType, templateFile) in TemplateFiles)
        {
            var bodyTemplate = File.ReadAllText(Path.Combine(root, "NotificationTypes", templateFile));
            var result = EmailTemplateRenderer.Render(
                notificationType,
                "Synthetic {{:ProductName:}} notification",
                "Synthetic preheader",
                bodyTemplate,
                baseTemplate,
                values,
                portalLinks,
                language);

            result.HtmlBody.ShouldContain($"lang=\"{language}\"");
            result.HtmlBody.ShouldNotContain("{{");
            result.TextBody.ShouldNotContain("{{");
            result.TextBody.ShouldNotBeNullOrWhiteSpace();
        }

        Should.NotThrow(() => EmailTemplateRenderer.Render(
            NotificationType.AccountCreated,
            "Synthetic notification",
            string.Empty,
            File.ReadAllText(Path.Combine(root, "NotificationTypes", "AccountCreated.html")),
            baseTemplate,
            values,
            portalLinks,
            language));
    }

    private static Dictionary<string, string> CreateSyntheticValues(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = language == "fr" ? "Élodie" : "Ada",
            ["OtpCode"] = "123456",
            ["OtpExpiresAtUtc"] = language == "fr" ? "3 déc. 2026 · 19:45 UTC" : "3 Dec 2026 · 19:45 UTC",
            ["IpAddress"] = "192.0.2.42",
            ["UserAgent"] = "Synthetic Browser 1.0",
            ["LockedUntilUtc"] = language == "fr" ? "3 déc. 2026 · 19:45 UTC" : "3 Dec 2026 · 19:45 UTC",
            ["InvoiceNumber"] = "INV-SYNTHETIC-001",
            ["InvoiceDate"] = language == "fr" ? "3 déc. 2026" : "3 Dec 2026",
            ["AmountDue"] = language == "fr" ? "1 234,50" : "1,234.50",
            ["Currency"] = "EUR",
            ["PeriodEnd"] = language == "fr" ? "3 déc. 2026" : "3 Dec 2026"
        };
}
