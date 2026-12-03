namespace BackendProjectTemplate.Infrastructure.Notifications;

public sealed class EmailNotificationsOptions
{
    public const string SectionName = "Notifications:Email";

    public string FromAddress { get; init; } = string.Empty;
    public string FromName { get; init; } = string.Empty;
    public string TemplateSetsRootPath { get; init; } = "EmailTemplates/TemplateSets";
    public string DefaultBrandKey { get; init; } = "default";
    public string BaseTemplateFileName { get; init; } = "BaseTemplate.html";
    public string NotificationTemplatesFolder { get; init; } = "NotificationTypes";
    public string UserPortalBaseUrl { get; init; } = "https://localhost:9000";
    public string AdminPortalBaseUrl { get; init; } = "https://localhost:9001";

    /// <summary>
    /// Development-only escape hatch that permits http:// portal URLs on loopback hosts.
    /// Rejected at startup outside the Development environment.
    /// </summary>
    public bool AllowLoopbackHttpPortalUrls { get; init; }
    public Dictionary<string, EmailBrandOptions> Brands { get; init; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["default"] = new()
        {
            ProductName = "Backend Project Template",
            BrandMarkText = "B"
        }
    };
    public MailtrapOptions Mailtrap { get; init; } = new();

    public void Validate(bool isDevelopment = false)
    {
        if (AllowLoopbackHttpPortalUrls && !isDevelopment)
        {
            throw new InvalidOperationException(
                $"{nameof(AllowLoopbackHttpPortalUrls)} may only be enabled in the Development environment.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(FromAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(FromName);
        ArgumentException.ThrowIfNullOrWhiteSpace(TemplateSetsRootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(DefaultBrandKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(BaseTemplateFileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(NotificationTemplatesFolder);

        ValidateHttpsBaseUrl(UserPortalBaseUrl, nameof(UserPortalBaseUrl));
        ValidateHttpsBaseUrl(AdminPortalBaseUrl, nameof(AdminPortalBaseUrl));

        if (!Brands.TryGetValue(DefaultBrandKey, out _))
        {
            throw new InvalidOperationException($"Email brand configuration '{DefaultBrandKey}' is required.");
        }

        foreach (var (brandKey, brand) in Brands)
        {
            ValidateBrandKey(brandKey);
            brand.Validate(brandKey);
        }
    }

    public EmailBrandOptions ResolveBrand(string? brandKey) =>
        !string.IsNullOrWhiteSpace(brandKey) && Brands.TryGetValue(brandKey, out var brand)
            ? brand
            : Brands[DefaultBrandKey];

    internal static void ValidateBrandKey(string brandKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(brandKey);
        if (brandKey.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_')))
        {
            throw new InvalidOperationException(
                "Email brand keys may contain only ASCII letters, digits, hyphens and underscores.");
        }
    }

    private void ValidateHttpsBaseUrl(string value, string propertyName)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !IsPermittedPortalScheme(uri) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException($"{propertyName} must be an absolute HTTPS URL without a query or fragment.");
        }
    }

    private bool IsPermittedPortalScheme(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps ||
        (AllowLoopbackHttpPortalUrls && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);

    public sealed class MailtrapOptions
    {
        public string ApiToken { get; init; } = string.Empty;
        public bool UseBulkApi { get; init; }
        public long? InboxId { get; init; }
        public string WebhookSigningSecret { get; init; } = string.Empty;

        public void Validate()
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(ApiToken);
        }
    }
}
