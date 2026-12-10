using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using static BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_AddingInvoiceLine_WithUnsupportedAmounts_Should
{
    [Fact]
    public void AcceptTheMaximumRepresentableTotalAtTheCurrencyPrecision()
    {
        var invoice = CreateDraft();
        var maximumAtCurrencyPrecision = decimal.Round(FinancialDocumentMoney.MaximumAmount, 2, MidpointRounding.ToZero);

        invoice.AddLine("Boundary", 1, maximumAtCurrencyPrecision, 0, TaxSnapshot.NoTax());

        invoice.GrandTotal.ShouldBe(maximumAtCurrencyPrecision);
    }

    [Fact]
    public void RejectAmountsAndQuantitiesBeyondPersistedPrecision()
    {
        var invoice = CreateDraft();

        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Too large", 1, 10_000_000_000_000_000_000m, 0, TaxSnapshot.NoTax()));
        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Sub-minor", 1, 10.001m, 0, TaxSnapshot.NoTax()));
        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Quantity", 1_000_000_000_000m, 1, 0, TaxSnapshot.NoTax()));
        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Quantity scale", 1.0000001m, 1, 0, TaxSnapshot.NoTax()));
        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Product", 999_999_999_999m, 9_999_999_999_999_999m, 0, TaxSnapshot.NoTax()));
        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Decimal overflow", 999_999_999_999m, 79_000_000_000_000_000_000_000_000_000m / 1_000_000_000m, 0, TaxSnapshot.NoTax()));
        invoice.Lines.ShouldBeEmpty();
        invoice.GrandTotal.ShouldBe(0);
    }

    [Fact]
    public void LeaveTheDraftUnchangedWhenAccumulatedTotalsOverflow()
    {
        var invoice = CreateDraft();
        var large = decimal.Round(FinancialDocumentMoney.MaximumAmount, 2, MidpointRounding.ToZero) - 1m;
        invoice.AddLine("First", 1, large, 0, TaxSnapshot.NoTax());
        var totalsBefore = (invoice.Subtotal, invoice.TaxAmount, invoice.GrandTotal);

        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Second", 1, 2m, 0, TaxSnapshot.ExplicitRate("VAT", 7.5m)));

        invoice.Lines.Count.ShouldBe(1);
        (invoice.Subtotal, invoice.TaxAmount, invoice.GrandTotal).ShouldBe(totalsBefore);
        invoice.AddLine("Fits", 1, 0.99m, 0, TaxSnapshot.NoTax());
        invoice.Lines.Count.ShouldBe(2);
    }

    private static Invoice CreateDraft() =>
        Invoice.CreateDraft(External(TenantAccount(Guid.CreateVersion7())), Snapshot(Naira()));
}
