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

    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ProductName);
        ArgumentException.ThrowIfNullOrWhiteSpace(BrandMarkText);

        if (BrandMarkText.Trim().Length > 3)
        {
            throw new InvalidOperationException("Email brand mark must not exceed three characters.");
        }

        if (!string.IsNullOrWhiteSpace(SupportEmail) &&
            (!MailAddress.TryCreate(SupportEmail.Trim(), out var address) ||
             !string.Equals(address.Address, SupportEmail.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Email brand support email must be a plain email address.");
        }

        if (!string.IsNullOrWhiteSpace(PrivacyUrl) &&
            (!Uri.TryCreate(PrivacyUrl.Trim(), UriKind.Absolute, out var uri) ||
             uri.Scheme != Uri.UriSchemeHttps ||
             !string.IsNullOrEmpty(uri.UserInfo)))
        {
            throw new InvalidOperationException("Email brand privacy URL must be an absolute HTTPS URL without credentials.");
        }
    }
}
