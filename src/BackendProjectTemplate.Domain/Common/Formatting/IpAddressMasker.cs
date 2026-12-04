using System.Net;
using System.Net.Sockets;

namespace BackendProjectTemplate.Domain.Common.Formatting;

public static class IpAddressMasker
{
    /// <summary>
    /// Masks an IP for display in email: IPv4 keeps the first two octets (102.89.x.x); IPv6 keeps the first
    /// three groups. Unparseable input returns null so the row is omitted.
    /// </summary>
    public static string? Mask(string? ipAddress)
    {
        if (string.IsNullOrWhiteSpace(ipAddress) || !IPAddress.TryParse(ipAddress.Trim(), out var address))
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var octets = address.GetAddressBytes();
            return $"{octets[0]}.{octets[1]}.x.x";
        }

        var bytes = address.GetAddressBytes();
        var groups = Enumerable.Range(0, 3).Select(index => ((bytes[index * 2] << 8) | bytes[(index * 2) + 1]).ToString("x"));
        return $"{string.Join(':', groups)}:x:x:x:x:x";
    }
}
