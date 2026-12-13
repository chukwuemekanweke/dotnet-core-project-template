using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.Reading;

public sealed class When_EncodingFinancialDocumentCursors_Should
{
    private static readonly Guid Id = Guid.CreateVersion7();

    public static TheoryData<InvoiceSortField, FinancialDocumentListPosition> InvoicePositions => new()
    {
        { InvoiceSortField.IssuedAt, new(new DateTimeOffset(2026, 12, 1, 9, 30, 15, 123, TimeSpan.Zero).AddTicks(4567), null, null, Id) },
        { InvoiceSortField.DueAt, new(null, null, null, Id) },
        { InvoiceSortField.PaidAt, new(new DateTimeOffset(2026, 12, 1, 10, 30, 0, TimeSpan.FromHours(1)).ToUniversalTime(), null, null, Id) },
        { InvoiceSortField.Total, new(null, 1234.567890123m, null, Id) },
        { InvoiceSortField.Number, new(null, null, "INV-2026-000042", Id) },
        { InvoiceSortField.Number, new(null, null, null, Id) }
    };

    [Theory]
    [MemberData(nameof(InvoicePositions))]
    public void RoundTripInvoicePositionsExactly(InvoiceSortField sortBy, FinancialDocumentListPosition position)
    {
        foreach (var direction in Enum.GetValues<FinancialDocumentSortDirection>())
        {
            var cursor = FinancialDocumentCursor.Encode(sortBy, direction, position);

            FinancialDocumentCursor.Decode(cursor, sortBy, direction).ShouldBe(position);
        }
    }

    [Fact]
    public void RoundTripReceiptPositionsExactly()
    {
        var position = new FinancialDocumentListPosition(null, 0.000000001m, null, Id);

        var cursor = FinancialDocumentCursor.Encode(ReceiptSortField.Amount, FinancialDocumentSortDirection.Ascending, position);

        FinancialDocumentCursor.Decode(cursor, ReceiptSortField.Amount, FinancialDocumentSortDirection.Ascending).ShouldBe(position);
    }

    [Fact]
    public void TreatABlankCursorAsTheFirstPage()
    {
        FinancialDocumentCursor.TryDecode(null, InvoiceSortField.IssuedAt, FinancialDocumentSortDirection.Descending, out var position)
            .ShouldBeTrue();
        position.ShouldBeNull();
    }

    [Fact]
    public void RejectCursorsIssuedForAnotherSortDirectionOrDocumentType()
    {
        var position = new FinancialDocumentListPosition(null, 10m, null, Id);
        var cursor = FinancialDocumentCursor.Encode(InvoiceSortField.Total, FinancialDocumentSortDirection.Ascending, position);

        FinancialDocumentCursor.TryDecode(cursor, InvoiceSortField.Total, FinancialDocumentSortDirection.Descending, out _).ShouldBeFalse();
        FinancialDocumentCursor.TryDecode(cursor, InvoiceSortField.IssuedAt, FinancialDocumentSortDirection.Ascending, out _).ShouldBeFalse();
        FinancialDocumentCursor.TryDecode(cursor, ReceiptSortField.Amount, FinancialDocumentSortDirection.Ascending, out _).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(
            () => FinancialDocumentCursor.Decode(cursor, InvoiceSortField.Number, FinancialDocumentSortDirection.Ascending));
    }

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("bnVsbA==")]
    [InlineData("e30=")]
    public void RejectMalformedCursors(string cursor)
    {
        FinancialDocumentCursor.TryDecode(cursor, ReceiptSortField.IssuedAt, FinancialDocumentSortDirection.Descending, out _)
            .ShouldBeFalse();
    }
}
