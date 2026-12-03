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
            ["PayNowUrl"] = "billing",
            ["ActiveSessionsUrl"] = "security",
            ["SecureAccountUrl"] = "security",
            ["SecuritySettingsUrl"] = "security",
            ["ContinueSetupUrl"] = "confirm-email"
        };

    public static EmailPortalLinks Resolve(EmailNotificationsOptions options, EmailBrandOptions brand)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Product"] = brand.ProductName,
            ["ProductName"] = brand.ProductName,
            ["BrandMarkText"] = brand.BrandMarkText,
            ["AdminPortalUrl"] = Combine(options.AdminPortalBaseUrl, string.Empty)
        };

        foreach (var (key, route) in UserPortalRoutes)
        {
            values[key] = Combine(options.UserPortalBaseUrl, route);
        }

        AddOptional(values, "SupportEmail", brand.SupportEmail);
        AddOptional(values, "OrganizationName", brand.OrganizationName);
        AddOptional(values, "PostalAddress", brand.PostalAddress);
        AddOptional(values, "PrivacyUrl", brand.PrivacyUrl);

        var allowedUrls = values
            .Where(pair => pair.Key.EndsWith("Url", StringComparison.Ordinal))
            .Select(pair => pair.Value)
            .ToHashSet(StringComparer.Ordinal);

        return new EmailPortalLinks(values, allowedUrls);
    }

    private static string Combine(string baseUrl, string relativePath)
    {
        var normalizedBase = baseUrl.EndsWith("/", StringComparison.Ordinal) ? baseUrl : $"{baseUrl}/";
        return new Uri(new Uri(normalizedBase, UriKind.Absolute), relativePath).AbsoluteUri;
    }

    private static void AddOptional(Dictionary<string, string> values, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            values[key] = value.Trim();
        }
    }
}
