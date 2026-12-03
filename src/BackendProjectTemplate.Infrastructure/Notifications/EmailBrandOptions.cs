using System.Net.Mail;

namespace BackendProjectTemplate.Infrastructure.Notifications;

public sealed class EmailBrandOptions
{
    public string ProductName { get; init; } = string.Empty;
    public string BrandMarkText { get; init; } = string.Empty;
    public string? SupportEmail { get; init; }
    public string? OrganizationName { get; init; }
    public string? PostalAddress { get; init; }
    public string? PrivacyUrl { get; init; }

    internal void Validate(string brandKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ProductName);
        ArgumentException.ThrowIfNullOrWhiteSpace(BrandMarkText);

        if (BrandMarkText.Trim().Length > 3)
        {
            throw new InvalidOperationException($"Email brand '{brandKey}' mark must not exceed three characters.");
        }

        if (!string.IsNullOrWhiteSpace(SupportEmail))
        {
            _ = new MailAddress(SupportEmail);
        }

        if (!string.IsNullOrWhiteSpace(PrivacyUrl) &&
            (!Uri.TryCreate(PrivacyUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException($"Email brand '{brandKey}' privacy URL must be an absolute HTTPS URL.");
        }
    }
}
