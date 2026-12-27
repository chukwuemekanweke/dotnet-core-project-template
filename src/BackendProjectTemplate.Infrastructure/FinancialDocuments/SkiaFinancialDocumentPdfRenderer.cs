using BackendProjectTemplate.Application.FinancialDocuments.Rendering;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using SkiaSharp;
using System.Globalization;

namespace BackendProjectTemplate.Infrastructure.FinancialDocuments;

public sealed class SkiaFinancialDocumentPdfRenderer : IFinancialDocumentPdfRenderer
{
    private const float PageWidth = 595;
    private const float PageHeight = 842;
    private const float Margin = 42;

    public void RenderInvoice(
        InvoiceDetailReadModel invoice,
        DateTimeOffset evaluationInstantUtc,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(destination);
        using var layout = new PdfLayout("Invoice", destination, cancellationToken);
        var summary = invoice.Summary;
        var displayStatus = InvoiceDisplayStatusRules.Resolve(summary.Status, summary.DueAtUtc, evaluationInstantUtc);
        layout.DrawDocumentHeading("INVOICE", summary.Number, displayStatus.ToString());
        layout.DrawKeyValues([
            ("Issue date", FormatDate(summary.IssuedAtUtc)),
            (summary.Status == InvoiceStatus.Void ? "Original due date" : "Payment due", FormatDate(summary.DueAtUtc)),
            ("Currency", summary.CurrencyCode)
        ]);
        layout.DrawParties(invoice.Issuer, invoice.Recipient);
        layout.DrawInvoiceTable(invoice.Lines, summary.CurrencyDecimalPlaces);

        var amountPaid = summary.Status == InvoiceStatus.Paid ? summary.GrandTotal : 0m;
        var outstanding = summary.Status is InvoiceStatus.Issued or InvoiceStatus.Overdue ? summary.GrandTotal : 0m;
        layout.DrawMoneySummary([
            ("Subtotal", summary.Subtotal),
            ("Discount", -summary.TotalDiscount),
            ("Tax", summary.TaxAmount),
            ("Original invoice amount", summary.GrandTotal),
            ("Amount paid", amountPaid),
            ("Outstanding", outstanding)
        ], summary.CurrencyCode, summary.CurrencyDecimalPlaces);

        if (summary.Status == InvoiceStatus.Void)
        {
            layout.DrawNotice("VOID — this invoice is not payable.", new SKColor(153, 27, 27));
        }
        if (invoice.Settlement is { } settlement)
        {
            layout.DrawSection("Payment information");
            layout.DrawKeyValues([
                ("Payment reference", settlement.MerchantReference),
                ("Payment date", FormatDate(settlement.CompletedAtUtc)),
                ("Payment method", FormatPaymentMethod(settlement))
            ]);
        }
        if (summary.Receipt is { } receipt)
        {
            layout.DrawKeyValues([("Associated receipt", receipt.Number)]);
        }
        layout.Complete();
    }

    public void RenderReceipt(
        ReceiptDetailReadModel receipt,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        ArgumentNullException.ThrowIfNull(destination);
        using var layout = new PdfLayout("Receipt", destination, cancellationToken);
        var summary = receipt.Summary;
        layout.DrawDocumentHeading("RECEIPT", summary.Number, "PAID");
        layout.DrawKeyValues([
            ("Receipt issued", FormatDate(summary.IssuedAtUtc)),
            ("Payment verified", FormatDate(summary.VerifiedPaymentAtUtc)),
            ("Currency", summary.CurrencyCode)
        ]);
        layout.DrawParties(receipt.Issuer, receipt.Recipient);
        if (receipt.InvoiceBreakdown is { } breakdown)
        {
            layout.DrawInvoiceTable(breakdown.Lines, summary.CurrencyDecimalPlaces);
            layout.DrawMoneySummary([
                ("Subtotal", breakdown.Subtotal),
                ("Discount", -breakdown.TotalDiscount),
                ("Tax", breakdown.TaxAmount),
                ("Invoice total", breakdown.GrandTotal),
                ("Total amount received", summary.AmountReceived)
            ], summary.CurrencyCode, summary.CurrencyDecimalPlaces);
        }
        else
        {
            layout.DrawSection("Payment breakdown");
            layout.DrawWrappedText(summary.Description);
            layout.DrawMoneySummary([("Total amount received", summary.AmountReceived)], summary.CurrencyCode, summary.CurrencyDecimalPlaces);
        }
        layout.DrawSection("Payment information");
        layout.DrawKeyValues([
            ("Payment reference", summary.Payment.MerchantReference),
            ("Payment date", FormatDate(summary.VerifiedPaymentAtUtc)),
            ("Payment method", FormatPaymentMethod(summary.Payment)),
            ("Associated invoice", summary.Invoice?.Number)
        ]);
        layout.Complete();
    }

    private static string? FormatDate(DateTimeOffset? value) =>
        value?.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    private static string? FormatPaymentMethod(FinancialDocumentPaymentReadModel payment) => payment.MethodType switch
    {
        PaymentMethodType.Card => "Card",
        PaymentMethodType.BankTransfer => "Bank transfer",
        PaymentMethodType.PaymentLink => "Payment link",
        _ => null
    };

    private sealed class PdfLayout : IDisposable
    {
        private const float ContentWidth = PageWidth - (2 * Margin);
        private const float FooterHeight = 24;
        private const float BodySize = 9.5f;
        private const float BodyLineHeight = 13;
        private const float CellPadding = 5;
        private const float TableHeaderHeight = 24;
        private static readonly SKColor Ink = new(30, 41, 59);
        private static readonly SKColor Muted = new(71, 85, 105);
        private static readonly SKColor Rule = new(203, 213, 225);
        private static readonly SKColor Panel = new(241, 245, 249);
        private readonly CancellationToken _cancellationToken;
        private readonly SKDocument _document;
        private readonly SKTypeface _regularTypeface;
        private readonly SKTypeface _boldTypeface;
        private readonly SKFont _bodyFont;
        private readonly SKFont _boldFont;
        private readonly SKPaint _paint = new() { IsAntialias = true };
        private SKCanvas? _canvas;
        private float _y;
        private int _pageNumber;
        private bool _completed;

        public PdfLayout(string title, Stream destination, CancellationToken cancellationToken)
        {
            _cancellationToken = cancellationToken;
            _cancellationToken.ThrowIfCancellationRequested();
            _document = SKDocument.CreatePdf(destination, new SKDocumentPdfMetadata { Title = title });
            _regularTypeface = LoadTypeface("Regular");
            _boldTypeface = LoadTypeface("Bold");
            _bodyFont = new SKFont(_regularTypeface, BodySize);
            _boldFont = new SKFont(_boldTypeface, BodySize);
            BeginPage();
        }

        public void DrawDocumentHeading(string heading, string? number, string status)
        {
            using var headingFont = new SKFont(_boldTypeface, 24);
            DrawText(heading, Margin, _y + 24, headingFont, Ink);
            _y += 29;
            DrawKeyValues([("Document number", number), ("Status", status)]);
            DrawRule();
        }

        public void DrawSection(string title)
        {
            EnsureSpace(34);
            _y += 8;
            using var font = new SKFont(_boldTypeface, 12);
            DrawText(title, Margin, _y + 14, font, Ink);
            _y += 23;
        }

        public void DrawKeyValues(IEnumerable<(string Label, string? Value)> values)
        {
            foreach (var (label, value) in values.Where(item => !string.IsNullOrWhiteSpace(item.Value)))
            {
                _cancellationToken.ThrowIfCancellationRequested();
                var wrapped = Wrap(value!, _bodyFont, ContentWidth - 120).ToArray();
                for (var index = 0; index < wrapped.Length; index++)
                {
                    EnsureSpace(BodyLineHeight + 3);
                    if (index == 0)
                    {
                        DrawText(label, Margin, _y + BodyLineHeight, _boldFont, Muted);
                    }
                    DrawText(wrapped[index], Margin + 120, _y + BodyLineHeight, _bodyFont, Ink);
                    _y += BodyLineHeight;
                }
                _y += 3;
            }
            _y += 5;
        }

        public void DrawParties(DocumentPartyReadModel? issuer, DocumentPartyReadModel? recipient)
        {
            if (issuer is null && recipient is null)
            {
                return;
            }
            DrawSection("Billing parties");
            var gap = 18f;
            var width = (ContentWidth - gap) / 2;
            var issuerLines = PartyLines(issuer).SelectMany(line => Wrap(line, _bodyFont, width - (2 * CellPadding))).ToArray();
            var recipientLines = PartyLines(recipient).SelectMany(line => Wrap(line, _bodyFont, width - (2 * CellPadding))).ToArray();
            const float boxHeading = 38;
            var rowCount = Math.Max(issuerLines.Length, recipientLines.Length);
            for (var offset = 0; offset < rowCount;)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                EnsureSpace(boxHeading + BodyLineHeight);
                var capacity = (int)((PageHeight - Margin - FooterHeight - _y - boxHeading) / BodyLineHeight);
                var count = Math.Min(rowCount - offset, capacity);
                var height = boxHeading + count * BodyLineHeight;
                if (offset < issuerLines.Length)
                {
                    DrawPartyBox(Margin, width, height, "ISSUER", issuerLines.Skip(offset).Take(count).ToArray());
                }
                if (offset < recipientLines.Length)
                {
                    DrawPartyBox(Margin + width + gap, width, height, "RECIPIENT", recipientLines.Skip(offset).Take(count).ToArray());
                }
                _y += height + 10;
                offset += count;
            }
        }

        public void DrawInvoiceTable(IReadOnlyList<InvoiceLineReadModel> lines, byte decimalPlaces)
        {
            if (lines.Count == 0)
            {
                return;
            }
            EnsureSpace(34 + TableHeaderHeight + 28);
            DrawSection("Items");
            DrawTableHeader();
            foreach (var line in lines.OrderBy(item => item.Sequence))
            {
                _cancellationToken.ThrowIfCancellationRequested();
                string[] values =
                [
                    line.Description,
                    line.Quantity.ToString("0.######", CultureInfo.InvariantCulture),
                    FormatAmount(line.UnitAmount, decimalPlaces),
                    FormatAmount(line.Discount, decimalPlaces),
                    $"{line.TaxCode} {line.TaxRate.ToString("0.##", CultureInfo.InvariantCulture)}%\n{FormatAmount(line.TaxAmount, decimalPlaces)}",
                    FormatAmount(line.Total, decimalPlaces)
                ];
                var cells = values.Select((value, index) => Wrap(value, _bodyFont, Columns[index].Width - 2 * CellPadding).ToArray()).ToArray();
                var lineCount = cells.Max(cell => cell.Length);
                var fullRowHeight = Math.Max(28, lineCount * BodyLineHeight + 2 * CellPadding);
                if (!HasSpace(fullRowHeight) && fullRowHeight <= PageHeight - 2 * Margin - FooterHeight - TableHeaderHeight)
                {
                    BeginPage();
                    DrawTableHeader();
                }

                for (var offset = 0; offset < lineCount;)
                {
                    if (!HasSpace(28))
                    {
                        BeginPage();
                        DrawTableHeader();
                    }
                    var capacity = (int)((PageHeight - Margin - FooterHeight - _y - 2 * CellPadding) / BodyLineHeight);
                    var count = Math.Min(lineCount - offset, capacity);
                    var rowHeight = Math.Max(28, count * BodyLineHeight + 2 * CellPadding);
                    var left = Margin;
                    for (var column = 0; column < Columns.Length; column++)
                    {
                        var width = Columns[column].Width;
                        DrawCellLines(left, width, rowHeight, cells[column].Skip(offset).Take(count).ToArray(),
                            column == 0 ? SKTextAlign.Left : SKTextAlign.Right);
                        left += width;
                    }
                    _y += rowHeight;
                    offset += count;
                }
            }
            _y += 10;
        }

        public void DrawMoneySummary(IEnumerable<(string Label, decimal Amount)> values, string currency, byte decimalPlaces)
        {
            const float horizontalPadding = 10;
            const float minimumGap = 18;
            const float rowGap = 6;
            const float minimumPanelWidth = 311;
            var sourceItems = values.ToArray();
            if (sourceItems.Length == 0)
            {
                return;
            }
            var items = sourceItems.Select((item, index) =>
            {
                var font = index == sourceItems.Length - 1 ? _boldFont : _bodyFont;
                var amount = Money(item.Amount, currency, decimalPlaces);
                return new
                {
                    item.Label,
                    Amount = amount,
                    Font = font,
                    RequiredWidth = font.MeasureText(item.Label) + minimumGap + font.MeasureText(amount) + (2 * horizontalPadding)
                };
            }).ToArray();
            var panelWidth = Math.Clamp(items.Max(item => item.RequiredWidth), minimumPanelWidth, ContentWidth);
            var innerWidth = panelWidth - (2 * horizontalPadding);
            var rows = items.Select(item => new
            {
                Item = item,
                IsStacked = item.Font.MeasureText(item.Label) + minimumGap + item.Font.MeasureText(item.Amount) > innerWidth
            }).ToArray();
            var height = 14 + rows.Sum(row => row.IsStacked ? (2 * BodyLineHeight) + rowGap : BodyLineHeight + rowGap);
            EnsureSpace(height + 12);
            var left = PageWidth - Margin - panelWidth;
            _paint.Color = Panel;
            _canvas!.DrawRoundRect(new SKRect(left, _y, PageWidth - Margin, _y + height), 4, 4, _paint);
            var baseline = _y + 17;
            foreach (var row in rows)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                DrawText(row.Item.Label, left + horizontalPadding, baseline, row.Item.Font, Ink);
                if (row.IsStacked)
                {
                    baseline += BodyLineHeight;
                }
                DrawRightAligned(row.Item.Amount, PageWidth - Margin - horizontalPadding, baseline, row.Item.Font, Ink);
                baseline += BodyLineHeight + rowGap;
            }
            _y += height + 10;
        }

        public void DrawNotice(string text, SKColor color)
        {
            var wrapped = Wrap(text, _boldFont, ContentWidth - 18).ToArray();
            var height = wrapped.Length * BodyLineHeight + 16;
            EnsureSpace(height);
            _paint.Color = new SKColor(color.Red, color.Green, color.Blue, 24);
            _canvas!.DrawRoundRect(new SKRect(Margin, _y, PageWidth - Margin, _y + height), 4, 4, _paint);
            for (var index = 0; index < wrapped.Length; index++)
            {
                DrawText(wrapped[index], Margin + 9, _y + 13 + (index * BodyLineHeight), _boldFont, color);
            }
            _y += height + 8;
        }

        public void DrawWrappedText(string value)
        {
            foreach (var line in Wrap(value, _bodyFont, ContentWidth))
            {
                EnsureSpace(BodyLineHeight);
                DrawText(line, Margin, _y + BodyLineHeight, _bodyFont, Ink);
                _y += BodyLineHeight;
            }
            _y += 6;
        }

        public void Complete()
        {
            _cancellationToken.ThrowIfCancellationRequested();
            EndPage();
            _document.Close();
            _completed = true;
        }

        public void Dispose()
        {
            if (!_completed)
            {
                EndPage();
                _document.Close();
            }
            _bodyFont.Dispose();
            _boldFont.Dispose();
            _regularTypeface.Dispose();
            _boldTypeface.Dispose();
            _paint.Dispose();
            _document.Dispose();
        }

        private static SKTypeface LoadTypeface(string weight)
        {
            var name = $"NotoSans-{weight}.ttf";
            using var stream = typeof(SkiaFinancialDocumentPdfRenderer).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"Missing PDF font resource '{name}'.");
            using var data = SKData.Create(stream);
            return SKTypeface.FromData(data) ?? throw new InvalidOperationException($"Invalid PDF font resource '{name}'.");
        }

        private void DrawPartyBox(float left, float width, float height, string heading, IReadOnlyList<string> lines)
        {
            _paint.Style = SKPaintStyle.Stroke;
            _paint.Color = Rule;
            _canvas!.DrawRoundRect(new SKRect(left, _y, left + width, _y + height), 4, 4, _paint);
            _paint.Style = SKPaintStyle.Fill;
            DrawText(heading, left + CellPadding, _y + 15, _boldFont, Muted);
            for (var index = 0; index < lines.Count; index++)
            {
                DrawText(lines[index], left + CellPadding, _y + 31 + (index * BodyLineHeight), _bodyFont, Ink);
            }
        }

        private static IEnumerable<string> PartyLines(DocumentPartyReadModel? party)
        {
            if (party is null)
            {
                yield break;
            }
            foreach (var value in new[]
            {
                party.Name, party.AddressLine1, party.AddressLine2,
                JoinNonEmpty(", ", party.City, party.Region, party.PostalCode), party.CountryCode,
                party.TaxIdentifier is null ? null : $"Tax ID: {party.TaxIdentifier}", party.Email, party.Phone
            }.Where(value => !string.IsNullOrWhiteSpace(value)))
            {
                foreach (var line in value!.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
                {
                    yield return line;
                }
            }
        }

        private static readonly (string Label, float Width)[] Columns =
            [("Description", 160), ("Qty", 45), ("Unit price", 76), ("Discount", 76), ("Tax", 78), ("Total", 76)];

        private void DrawTableHeader()
        {
            EnsureSpace(TableHeaderHeight);
            _paint.Color = Ink;
            _canvas!.DrawRect(new SKRect(Margin, _y, PageWidth - Margin, _y + TableHeaderHeight), _paint);
            var left = Margin;
            foreach (var (label, width) in Columns)
            {
                if (left == Margin)
                {
                    DrawText(label, left + CellPadding, _y + 16, _boldFont, SKColors.White);
                }
                else
                {
                    DrawRightAligned(label, left + width - CellPadding, _y + 16, _boldFont, SKColors.White);
                }
                left += width;
            }
            _y += TableHeaderHeight;
        }

        private void DrawCellLines(float left, float width, float height, IReadOnlyList<string> lines, SKTextAlign alignment)
        {
            _paint.Style = SKPaintStyle.Stroke;
            _paint.Color = Rule;
            _canvas!.DrawRect(new SKRect(left, _y, left + width, _y + height), _paint);
            _paint.Style = SKPaintStyle.Fill;
            var x = alignment == SKTextAlign.Right ? left + width - CellPadding : left + CellPadding;
            for (var index = 0; index < lines.Count; index++)
            {
                DrawText(lines[index], x, _y + CellPadding + BodyLineHeight + (index * BodyLineHeight), _bodyFont, Ink, alignment);
            }
        }

        private void EnsureSpace(float height)
        {
            if (!HasSpace(height))
            {
                BeginPage();
            }
        }
        private bool HasSpace(float height) => _y + height <= PageHeight - Margin - FooterHeight;
        private void BeginPage()
        {
            EndPage();
            _canvas = _document.BeginPage(PageWidth, PageHeight);
            _pageNumber++;
            _y = Margin;
        }
        private void EndPage()
        {
            if (_canvas is null)
            {
                return;
            }
            DrawRule(PageHeight - Margin - 14);
            DrawRightAligned($"Page {_pageNumber}", PageWidth - Margin, PageHeight - Margin, _bodyFont, Muted);
            _document.EndPage();
            _canvas = null;
        }
        private void DrawRule(float? y = null)
        {
            _paint.Color = Rule;
            _paint.StrokeWidth = 1;
            _canvas!.DrawLine(Margin, y ?? _y, PageWidth - Margin, y ?? _y, _paint);
            if (!y.HasValue)
            {
                _y += 10;
            }
        }
        private void DrawRightAligned(string value, float x, float baseline, SKFont font, SKColor color) =>
            DrawText(value, x, baseline, font, color, SKTextAlign.Right);
        private void DrawText(string value, float x, float baseline, SKFont font, SKColor color, SKTextAlign align = SKTextAlign.Left)
        {
            _paint.Color = color;
            _canvas!.DrawText(value, x, baseline, align, font, _paint);
        }

        private static IEnumerable<string> Wrap(string value, SKFont font, float maximumWidth)
        {
            var normalized = value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            foreach (var sourceLine in normalized.Split('\n'))
            {
                if (sourceLine.Length == 0)
                {
                    yield return string.Empty;
                    continue;
                }
                var current = string.Empty;
                foreach (var token in sourceLine.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    foreach (var segment in SplitToken(token, font, maximumWidth))
                    {
                        var candidate = current.Length == 0 ? segment : $"{current} {segment}";
                        if (font.MeasureText(candidate) <= maximumWidth)
                        {
                            current = candidate;
                        }
                        else
                        {
                            if (current.Length > 0)
                            {
                                yield return current;
                            }
                            current = segment;
                        }
                    }
                }
                if (current.Length > 0)
                {
                    yield return current;
                }
            }
        }

        private static IEnumerable<string> SplitToken(string token, SKFont font, float maximumWidth)
        {
            if (font.MeasureText(token) <= maximumWidth)
            {
                yield return token;
                yield break;
            }
            var current = string.Empty;
            var enumerator = StringInfo.GetTextElementEnumerator(token);
            while (enumerator.MoveNext())
            {
                var element = enumerator.GetTextElement();
                var candidate = current + element;
                if (current.Length > 0 && font.MeasureText(candidate) > maximumWidth)
                {
                    yield return current;
                    current = element;
                }
                else
                {
                    current = candidate;
                }
            }
            if (current.Length > 0)
            {
                yield return current;
            }
        }

        private static string JoinNonEmpty(string separator, params string?[] values) =>
            string.Join(separator, values.Where(value => !string.IsNullOrWhiteSpace(value)));
        private static string Money(decimal value, string currencyCode, byte decimalPlaces) =>
            $"{currencyCode} {FormatAmount(value, decimalPlaces)}";

        private static string FormatAmount(decimal value, byte decimalPlaces) =>
            value.ToString($"F{decimalPlaces}", CultureInfo.InvariantCulture);
    }
}
