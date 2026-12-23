using BackendProjectTemplate.Application.FinancialDocuments.Rendering;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using SkiaSharp;
using System.Globalization;

namespace BackendProjectTemplate.Infrastructure.FinancialDocuments;

public sealed class SkiaFinancialDocumentPdfRenderer : IFinancialDocumentPdfRenderer
{
    private const float PageWidth = 595;
    private const float PageHeight = 842;
    private const float Margin = 48;
    private const float LineHeight = 18;

    public FinancialDocumentPdfFile RenderInvoice(InvoiceDetailReadModel invoice)
    {
        var summary = invoice.Summary;
        var lines = new List<string>
        {
            $"INVOICE {summary.Number ?? summary.Id.ToString("D", CultureInfo.InvariantCulture)}",
            $"Status: {summary.Status}",
            $"Issued: {FormatDate(summary.IssuedAtUtc)}",
            $"Due: {FormatDate(summary.DueAtUtc)}",
            string.Empty,
            $"From: {FormatParty(invoice.Issuer)}",
            $"To: {FormatParty(invoice.Recipient)}",
            string.Empty,
            "Items"
        };

        lines.AddRange(invoice.Lines.OrderBy(line => line.Sequence).Select(line =>
            $"{line.Description} | {line.Quantity:0.##} x {Money(line.UnitAmount, summary.CurrencyCode, summary.CurrencyDecimalPlaces)} | {Money(line.Total, summary.CurrencyCode, summary.CurrencyDecimalPlaces)}"));
        lines.Add(string.Empty);
        lines.Add($"Subtotal: {Money(summary.Subtotal, summary.CurrencyCode, summary.CurrencyDecimalPlaces)}");
        lines.Add($"Discount: {Money(summary.TotalDiscount, summary.CurrencyCode, summary.CurrencyDecimalPlaces)}");
        lines.Add($"Tax: {Money(summary.TaxAmount, summary.CurrencyCode, summary.CurrencyDecimalPlaces)}");
        lines.Add($"Total: {Money(summary.GrandTotal, summary.CurrencyCode, summary.CurrencyDecimalPlaces)}");

        return Render(lines, $"invoice-{SafeNumber(summary.Number, summary.Id)}.pdf", "Invoice");
    }

    public FinancialDocumentPdfFile RenderReceipt(ReceiptDetailReadModel receipt)
    {
        var summary = receipt.Summary;
        var lines = new List<string>
        {
            $"RECEIPT {summary.Number}",
            $"Issued: {FormatDate(summary.IssuedAtUtc)}",
            $"Payment verified: {FormatDate(summary.VerifiedPaymentAtUtc)}",
            string.Empty,
            $"From: {FormatParty(receipt.Issuer)}",
            $"To: {FormatParty(receipt.Recipient)}",
            string.Empty,
            summary.Description,
            $"Amount received: {Money(summary.AmountReceived, summary.CurrencyCode, summary.CurrencyDecimalPlaces)}"
        };

        if (receipt.InvoiceBreakdown is { } breakdown)
        {
            lines.Add(string.Empty);
            lines.Add("Invoice items");
            lines.AddRange(breakdown.Lines.OrderBy(line => line.Sequence).Select(line =>
                $"{line.Description} | {Money(line.Total, summary.CurrencyCode, summary.CurrencyDecimalPlaces)}"));
        }

        return Render(lines, $"receipt-{SafeNumber(summary.Number, summary.Id)}.pdf", "Receipt");
    }

    private static FinancialDocumentPdfFile Render(IReadOnlyList<string> lines, string fileName, string title)
    {
        using var stream = new MemoryStream();
        using var document = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata { Title = title });
        using var typeface = SKTypeface.FromFamilyName("Arial") ?? SKTypeface.Default;
        using var font = new SKFont(typeface, 11);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };

        SKCanvas? canvas = null;
        var y = 0f;
        foreach (var line in lines.SelectMany(line => Wrap(line, font, PageWidth - (2 * Margin))))
        {
            if (canvas is null || y > PageHeight - Margin)
            {
                if (canvas is not null)
                {
                    document.EndPage();
                }

                canvas = document.BeginPage(PageWidth, PageHeight);
                y = Margin;
            }

            canvas.DrawText(line, Margin, y, SKTextAlign.Left, font, paint);
            y += LineHeight;
        }

        if (canvas is not null)
        {
            document.EndPage();
        }

        document.Close();
        return new FinancialDocumentPdfFile(stream.ToArray(), fileName);
    }

    private static IEnumerable<string> Wrap(string value, SKFont font, float maximumWidth)
    {
        if (string.IsNullOrEmpty(value))
        {
            yield return string.Empty;
            yield break;
        }

        var current = string.Empty;
        foreach (var word in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = current.Length == 0 ? word : $"{current} {word}";
            if (font.MeasureText(candidate) <= maximumWidth)
            {
                current = candidate;
                continue;
            }

            if (current.Length > 0)
            {
                yield return current;
            }

            current = word;
        }

        if (current.Length > 0)
        {
            yield return current;
        }
    }

    private static string FormatParty(DocumentPartyReadModel? party) =>
        party is null ? "Not recorded" : $"{party.Name}, {party.CountryCode}";

    private static string FormatDate(DateTimeOffset? value) =>
        value?.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) ?? "Not set";

    private static string Money(decimal value, string currencyCode, byte decimalPlaces) =>
        $"{currencyCode} {value.ToString($"F{decimalPlaces}", CultureInfo.InvariantCulture)}";

    private static string SafeNumber(string? number, Guid id)
    {
        var value = string.IsNullOrWhiteSpace(number) ? id.ToString("D", CultureInfo.InvariantCulture) : number;
        return string.Concat(value.Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-'));
    }
}
