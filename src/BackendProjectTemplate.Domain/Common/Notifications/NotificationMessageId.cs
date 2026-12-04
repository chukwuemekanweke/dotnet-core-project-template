using BackendProjectTemplate.Contracts.Commands.Notifications;
using System.Security.Cryptography;
using System.Text;

namespace BackendProjectTemplate.Domain.Common.Notifications;

/// <summary>
/// Derives a stable notification message ID from the business event or state transition that caused it,
/// so a re-run of the producing handler yields the same ID and the email log and inbox deduplicate it.
/// The result is a UUIDv7 (the message transport rejects anything else): its 48-bit timestamp is taken
/// from a v7 source ID, or from the hash otherwise, and the remaining bits come from the hash.
/// </summary>
public static class NotificationMessageId
{
    private const int TimestampLength = 6;

    public static Guid Derive(Guid sourceId, NotificationType notificationType, string? discriminator = null)
    {
        if (sourceId == Guid.Empty)
        {
            throw new ArgumentException("A notification source identity is required.", nameof(sourceId));
        }

        var input = $"{sourceId:N}|{(int)notificationType}|{discriminator}";
        Span<byte> bytes = stackalloc byte[16];
        SHA256.HashData(Encoding.UTF8.GetBytes(input)).AsSpan(0, 16).CopyTo(bytes);

        if (sourceId.Version == 7)
        {
            Span<byte> sourceBytes = stackalloc byte[16];
            sourceId.TryWriteBytes(sourceBytes, bigEndian: true, out _);
            sourceBytes[..TimestampLength].CopyTo(bytes);
        }

        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x70);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}
