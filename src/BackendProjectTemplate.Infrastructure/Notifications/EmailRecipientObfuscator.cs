using System.Security.Cryptography;
using System.Text;

namespace BackendProjectTemplate.Infrastructure.Notifications;

internal static class EmailRecipientObfuscator
{
    public static string Obfuscate(string recipient)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);
        var normalized = recipient.Trim().ToLowerInvariant();
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
        return $"recipient:{hash[..16]}";
    }

    public static string? Obfuscate(string[]? recipients) =>
        recipients is null || recipients.Length == 0
            ? null
            : string.Join(",", recipients.Select(Obfuscate));
}
