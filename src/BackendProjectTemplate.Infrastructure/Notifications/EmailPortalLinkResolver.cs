using System.Net.Mail;

namespace BackendProjectTemplate.Infrastructure.Notifications;

internal static class EmailPortalLinkResolver
{
    private static readonly IReadOnlyDictionary<string, string> UserPortalRoutes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DashboardUrl"] = "dashboard",
            ["BillingPortalUrl"] = "billing",
            ["BillingUrl"] = "billing",
            ["ChoosePlanUrl"] = "billing",
            ["ResubscribeUrl"] = "billing",
            ["ManageSubscriptionUrl"] = "billing",
            ["PlanDetailsUrl"] = "billing",
            ["PayNowUrl"] = "billing",
            ["WalletUrl"] = "dashboard",
            ["ActiveSessionsUrl"] = "security?tab=sessions",
            ["SecuritySettingsUrl"] = "security",
            ["SecureAccountUrl"] = "forgot-password",
            ["ResetPasswordUrl"] = "forgot-password",
            ["ContinueSetupUrl"] = "confirm-email",
            ["VerificationUrl"] = "verification"
        };

    /// <remarks>Options are validated at startup; this only builds URLs from those validated values.</remarks>
    /// <param name="includePreferencesLink">Only optional notices carry the email-preferences link; mandatory
    /// notices must not suggest they can be turned off. The key is always present (empty when excluded) so a
    /// payload can never supply it.</param>
    public static EmailTrustedValues Resolve(
        EmailNotificationsOptions options,
        bool includePreferencesLink = false,
        Guid? exportId = null,
        bool useUserPortalForExport = false,
        string? financialDocumentType = null,
        Guid? financialDocumentId = null)
    {
        var brand = options.Brand;
        var supportEmail = brand.SupportEmail?.Trim() ?? string.Empty;
        var text = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ProductName"] = brand.ProductName.Trim(),
            ["BrandMarkText"] = brand.BrandMarkText.Trim(),
            ["SupportEmail"] = supportEmail,
            ["OrganizationName"] = brand.OrganizationName?.Trim() ?? string.Empty,
            ["PostalAddress"] = brand.PostalAddress?.Trim() ?? string.Empty
        };
        var urls = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AdminPortalUrl"] = Combine(options.AdminPortalBaseUrl, string.Empty),
            ["PrivacyUrl"] = string.IsNullOrWhiteSpace(brand.PrivacyUrl)
                ? string.Empty
                : new Uri(brand.PrivacyUrl.Trim(), UriKind.Absolute).AbsoluteUri,
            ["SupportEmailUrl"] = supportEmail.Length == 0
                ? string.Empty
                : $"mailto:{new MailAddress(supportEmail).Address}"
        };

        foreach (var (key, route) in UserPortalRoutes)
        {
            urls[key] = Combine(options.UserPortalBaseUrl, route);
        }

        urls["EmailPreferencesUrl"] = includePreferencesLink
            ? Combine(options.UserPortalBaseUrl, "preferences")
            : string.Empty;
        urls["ExportDownloadUrl"] = exportId is { } id
            ? Combine(
                useUserPortalForExport ? options.UserPortalBaseUrl : options.AdminPortalBaseUrl,
                $"exports/{id:D}")
            : string.Empty;
        urls["FinancialDocumentUrl"] = financialDocumentId is { } documentId &&
            financialDocumentType is "invoice" or "receipt"
                ? Combine(options.UserPortalBaseUrl, $"billing/{financialDocumentType}s/{documentId:D}")
                : string.Empty;

        return new EmailTrustedValues(text, urls);
    }

    private static string Combine(string baseUrl, string relativePath)
    {
        var normalizedBase = baseUrl.EndsWith('/') ? baseUrl : $"{baseUrl}/";
        return new Uri(new Uri(normalizedBase, UriKind.Absolute), relativePath).AbsoluteUri;
    }
}
