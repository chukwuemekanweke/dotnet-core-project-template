using BackendProjectTemplate.Contracts.Commands.Notifications;
using System.Security.Cryptography;
using System.Text;

namespace BackendProjectTemplate.Domain.Common.Notifications;

/// <summary>
/// Derives a stable notification message ID from the business event or state transition that caused it,
/// so a re-run of the producing handler yields the same ID and the email log and inbox deduplicate it.
/// </summary>
public static class NotificationMessageId
{
    public static Guid Derive(Guid sourceId, NotificationType notificationType, string? discriminator = null)
    {
        if (sourceId == Guid.Empty)
        {
            throw new ArgumentException("A notification source identity is required.", nameof(sourceId));
        }

        var input = $"{sourceId:N}|{(int)notificationType}|{discriminator}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        var bytes = hash[..16];
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }
}
