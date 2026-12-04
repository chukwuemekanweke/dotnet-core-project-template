namespace BackendProjectTemplate.Infrastructure.Notifications;

public sealed class EmailNotificationsOptions
{
    public const string SectionName = "Notifications:Email";

    /// <summary>
    /// The template set every tenant falls back to. A fixed convention, not configuration: a tenant's set is
    /// the directory named after its brand key, and any file it lacks is read from this set instead.
    /// </summary>
    public const string DefaultTemplateSet = "default";

    public string FromAddress { get; init; } = string.Empty;
    public string FromName { get; init; } = string.Empty;
    /// <summary>Directory holding one sub-directory per template set (<c>{set}/{language}/...</c>).</summary>
    public string TemplateSetsRootPath { get; init; } = "EmailTemplates/TemplateSets";
    public string BaseTemplateFileName { get; init; } = "BaseTemplate.html";
    public string NotificationTemplatesFolder { get; init; } = "NotificationTypes";
    public string UserPortalBaseUrl { get; init; } = "https://localhost:9000";
    public string AdminPortalBaseUrl { get; init; } = "https://localhost:9001";

    /// <summary>
    /// Development-only escape hatch that permits http:// portal URLs on loopback hosts.
    /// Rejected at startup outside the Development environment.
    /// </summary>
    public bool AllowLoopbackHttpPortalUrls { get; init; }

    /// <summary>Application-wide branding shared by every tenant.</summary>
    public EmailBrandOptions Brand { get; init; } = new()
    {
        ProductName = "Backend Project Template",
        BrandMarkText = "B"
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
        ArgumentException.ThrowIfNullOrWhiteSpace(BaseTemplateFileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(NotificationTemplatesFolder);

        ValidatePortalBaseUrl(UserPortalBaseUrl, nameof(UserPortalBaseUrl));
        ValidatePortalBaseUrl(AdminPortalBaseUrl, nameof(AdminPortalBaseUrl));
        Brand.Validate();
    }

    private void ValidatePortalBaseUrl(string value, string propertyName)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !IsPermittedPortalScheme(uri) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException(
                $"{propertyName} must be an absolute HTTPS URL without credentials, a query or a fragment.");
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
