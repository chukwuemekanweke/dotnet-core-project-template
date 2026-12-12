using System.Text.Json;

namespace BackendProjectTemplate.Application.Common.Pagination;

/// <summary>
/// Opaque keyset cursor over a <c>(timestamp, id)</c> position, used by every list ordered by a timestamp and a unique id.
/// Lists request <c>Limit + 1</c> rows, return at most <c>Limit</c>, and emit the last returned row as the next cursor.
/// </summary>
public static class CursorPagination
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 100;

    /// <summary>Validation-friendly form of <see cref="Decode"/>: blank is valid (first page), malformed is not.</summary>
    public static bool TryDecode(string? cursor, out DateTimeOffset? timestampUtc, out Guid? entityId)
    {
        try
        {
            (timestampUtc, entityId) = Decode(cursor);
            return true;
        }
        catch (InvalidOperationException)
        {
            (timestampUtc, entityId) = (null, null);
            return false;
        }
    }

    public static bool IsValid(string? cursor) => TryDecode(cursor, out _, out _);

    public static (DateTimeOffset? CreatedAtUtc, Guid? EntityId) Decode(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return (null, null);
        }

        try
        {
            var bytes = Convert.FromBase64String(cursor);
            var payload = JsonSerializer.Deserialize<CursorPaginationPayload>(bytes);
            if (payload is null || payload.EntityId == Guid.Empty)
            {
                throw new InvalidOperationException("Invalid cursor.");
            }

            return (payload.CreatedAtUtc.ToUniversalTime(), payload.EntityId);
        }
        catch (Exception exception) when (exception is FormatException or JsonException or InvalidOperationException)
        {
            throw new InvalidOperationException("Invalid cursor.", exception);
        }
    }

    public static string Encode(DateTimeOffset createdAtUtc, Guid entityId)
    {
        var payload = new CursorPaginationPayload(createdAtUtc.ToUniversalTime(), entityId);
        var json = JsonSerializer.SerializeToUtf8Bytes(payload);
        return Convert.ToBase64String(json);
    }
}
