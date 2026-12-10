using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_CalculatingInvoice_WithExplicitTax_Should
{
    [Fact]
    public void PersistDeterministicMajorUnitTotals()
    {
        var invoice = CreateDraft();

        invoice.AddLine("Fractional service", 2.5m, 101, 1, TaxSnapshot.ExplicitRate("TEST_TAX", 7.5m));

        var line = invoice.Lines.ShouldHaveSingleItem();
        line.Subtotal.ShouldBe(252.50m);
        line.Discount.ShouldBe(1m);
        line.TaxAmount.ShouldBe(18.86m);
        line.Total.ShouldBe(270.36m);
        invoice.GrandTotal.ShouldBe(270.36m);
    }

    [Fact]
    public void RejectInvalidMoneyAndTaxInputs()
    {
        var invoice = CreateDraft();

        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Invalid", 0, 100, 0, TaxSnapshot.NoTax()));
        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Invalid", 1, 100, 101, TaxSnapshot.NoTax()));
        Should.Throw<ArgumentOutOfRangeException>(() => TaxSnapshot.ExplicitRate("INVALID", 100.01m));
    }

    [Fact]
    public void AllowFreeLinesAlongsideAChargeableLine()
    {
        var invoice = CreateDraft();

        invoice.AddLine("Included support", 1, 0, 0, TaxSnapshot.NoTax());
        invoice.AddLine("Subscription", 1, 10.00m, 0, TaxSnapshot.NoTax());

        invoice.Lines.Count.ShouldBe(2);
        invoice.GrandTotal.ShouldBe(10.00m);
    }

    private static Invoice CreateDraft()
    {
        var currency = FinancialDocumentTestData.Naira();
        var account = FinancialDocumentTestData.TenantAccount(Guid.CreateVersion7());
        return Invoice.CreateDraft(FinancialDocumentTestData.External(account), FinancialDocumentTestData.Snapshot(currency));
    }
}
