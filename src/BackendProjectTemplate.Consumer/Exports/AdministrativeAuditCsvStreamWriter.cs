using BackendProjectTemplate.Domain.Auditing.ReadModels;
using System.Globalization;

namespace BackendProjectTemplate.Consumer.Exports;

public static class AdministrativeAuditCsvStreamWriter
{
    public static readonly IReadOnlyList<string> Headers =
    [
        "id", "occurredAtUtc", "actorUserId", "actorDisplayName", "action", "targetType", "targetId",
        "targetDisplayName", "reason", "targetTenantId", "correlationId"
    ];

    private static readonly char[] FormulaPrefixes = ['=', '+', '-', '@', '\t', '\r'];
    private static readonly char[] QuotedCharacters = [',', '"', '\r', '\n'];

    public static Task WriteHeaderAsync(StreamWriter writer, CancellationToken cancellationToken) =>
        WriteRowAsync(writer, Headers, cancellationToken);

    public static Task WriteRowAsync(
        StreamWriter writer,
        AdministrativeAuditExportRow row,
        CancellationToken cancellationToken) =>
        WriteRowAsync(writer,
        [
            row.Id.ToString(),
            row.OccurredAtUtc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
            row.ActorUserId.ToString(),
            row.ActorDisplayName,
            row.Action,
            row.TargetType,
            row.TargetId.ToString(),
            row.TargetDisplayName,
            row.Reason,
            row.TargetTenantId?.ToString(),
            row.CorrelationId
        ], cancellationToken);

    public static string EscapeCell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var safe = value.IndexOfAny(FormulaPrefixes) == 0 ? "'" + value : value;
        return safe.IndexOfAny(QuotedCharacters) >= 0
            ? "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : safe;
    }

    private static async Task WriteRowAsync(
        StreamWriter writer,
        IReadOnlyList<string?> cells,
        CancellationToken cancellationToken)
    {
        for (var index = 0; index < cells.Count; index++)
        {
            if (index > 0)
            {
                await writer.WriteAsync(',');
            }

            await writer.WriteAsync(EscapeCell(cells[index]).AsMemory(), cancellationToken);
        }

        await writer.WriteAsync("\r\n".AsMemory(), cancellationToken);
    }
}
