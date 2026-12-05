using System.Text.Json;

namespace BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;

/// <summary>
/// Opaque continuation cursor for the tenant directory. It carries the <c>(Name, Id)</c> keyset position of
/// the last returned tenant, so pages neither skip nor repeat tenants that share a name.
/// </summary>
public static class TenantDirectoryCursor
{
    public static string Encode(string name, Guid tenantId) =>
        Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new TenantDirectoryCursorPayload(name, tenantId)));

    public static bool TryDecode(string? cursor, out TenantDirectoryCursorPayload? payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return true;
        }

        try
        {
            var decoded = JsonSerializer.Deserialize<TenantDirectoryCursorPayload>(Convert.FromBase64String(cursor));
            if (decoded?.Name is null || decoded.TenantId == Guid.Empty)
            {
                return false;
            }

            payload = decoded;
            return true;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return false;
        }
    }
}
