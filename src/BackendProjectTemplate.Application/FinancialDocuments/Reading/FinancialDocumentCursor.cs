using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using System.Globalization;
using System.Text.Json;

namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>
/// Opaque, sort-aware keyset cursor for invoice and receipt lists. It records the sort field and direction it was issued
/// for, so a cursor replayed with a different sort is rejected instead of silently skipping or repeating documents.
/// Keys round-trip exactly: timestamps as UTC ISO 8601, amounts as invariant decimals, numbers verbatim.
/// </summary>
public static class FinancialDocumentCursor
{
    public static string Encode(InvoiceSortField sortBy, FinancialDocumentSortDirection direction, FinancialDocumentListPosition position) =>
        Encode($"Invoice.{sortBy}", direction, KindOf(sortBy), position);

    public static string Encode(ReceiptSortField sortBy, FinancialDocumentSortDirection direction, FinancialDocumentListPosition position) =>
        Encode($"Receipt.{sortBy}", direction, KindOf(sortBy), position);

    /// <summary>Blank decodes to the first page (null position); anything malformed or from another sort is invalid.</summary>
    public static bool TryDecode(
        string? cursor,
        InvoiceSortField sortBy,
        FinancialDocumentSortDirection direction,
        out FinancialDocumentListPosition? position) =>
        TryDecode(cursor, $"Invoice.{sortBy}", direction, KindOf(sortBy), out position);

    /// <summary>Blank decodes to the first page (null position); anything malformed or from another sort is invalid.</summary>
    public static bool TryDecode(
        string? cursor,
        ReceiptSortField sortBy,
        FinancialDocumentSortDirection direction,
        out FinancialDocumentListPosition? position) =>
        TryDecode(cursor, $"Receipt.{sortBy}", direction, KindOf(sortBy), out position);

    public static FinancialDocumentListPosition? Decode(string? cursor, InvoiceSortField sortBy, FinancialDocumentSortDirection direction) =>
        TryDecode(cursor, sortBy, direction, out var position) ? position : throw new InvalidOperationException("Invalid cursor.");

    public static FinancialDocumentListPosition? Decode(string? cursor, ReceiptSortField sortBy, FinancialDocumentSortDirection direction) =>
        TryDecode(cursor, sortBy, direction, out var position) ? position : throw new InvalidOperationException("Invalid cursor.");

    private static string Encode(string sort, FinancialDocumentSortDirection direction, KeyKind kind, FinancialDocumentListPosition position)
    {
        var key = kind switch
        {
            KeyKind.Timestamp => position.Timestamp?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            KeyKind.Amount => position.Amount?.ToString(CultureInfo.InvariantCulture),
            _ => position.Number
        };
        var payload = new FinancialDocumentCursorPayload(sort, direction.ToString(), key, position.Id);
        return Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(payload));
    }

    private static bool TryDecode(
        string? cursor,
        string sort,
        FinancialDocumentSortDirection direction,
        KeyKind kind,
        out FinancialDocumentListPosition? position)
    {
        position = null;
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return true;
        }

        FinancialDocumentCursorPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<FinancialDocumentCursorPayload>(Convert.FromBase64String(cursor));
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return false;
        }

        if (payload is null || payload.Id == Guid.Empty || payload.Sort != sort || payload.Direction != direction.ToString())
        {
            return false;
        }

        if (payload.Key is null)
        {
            position = new FinancialDocumentListPosition(null, null, null, payload.Id);
            return true;
        }

        switch (kind)
        {
            case KeyKind.Timestamp when DateTimeOffset.TryParseExact(
                payload.Key, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var timestamp):
                position = new FinancialDocumentListPosition(timestamp.ToUniversalTime(), null, null, payload.Id);
                return true;
            case KeyKind.Amount when decimal.TryParse(
                payload.Key, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount):
                position = new FinancialDocumentListPosition(null, amount, null, payload.Id);
                return true;
            case KeyKind.Number:
                position = new FinancialDocumentListPosition(null, null, payload.Key, payload.Id);
                return true;
            default:
                return false;
        }
    }

    private static KeyKind KindOf(InvoiceSortField sortBy) => sortBy switch
    {
        InvoiceSortField.Total => KeyKind.Amount,
        InvoiceSortField.Number => KeyKind.Number,
        _ => KeyKind.Timestamp
    };

    private static KeyKind KindOf(ReceiptSortField sortBy) => sortBy switch
    {
        ReceiptSortField.Amount => KeyKind.Amount,
        ReceiptSortField.Number => KeyKind.Number,
        _ => KeyKind.Timestamp
    };

    private enum KeyKind
    {
        Timestamp,
        Amount,
        Number
    }
}
