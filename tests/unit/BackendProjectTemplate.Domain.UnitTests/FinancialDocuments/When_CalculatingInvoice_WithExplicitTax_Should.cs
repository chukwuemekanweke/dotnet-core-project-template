using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_CalculatingInvoice_WithExplicitTax_Should
{
    [Fact]
    public void PersistDeterministicMinorUnitTotals()
    {
        var invoice = CreateDraft();

        invoice.AddLine("Fractional service", 2.5m, 101, 1, TaxSnapshot.ExplicitRate("TEST_TAX", 750));

        var line = invoice.Lines.ShouldHaveSingleItem();
        line.SubtotalMinorUnits.ShouldBe(252);
        line.DiscountMinorUnits.ShouldBe(1);
        line.TaxMinorUnits.ShouldBe(19);
        line.TotalMinorUnits.ShouldBe(270);
        invoice.GrandTotalMinorUnits.ShouldBe(270);
    }

    [Fact]
    public void RejectInvalidMoneyAndTaxInputs()
    {
        var invoice = CreateDraft();

        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Invalid", 0, 100, 0, TaxSnapshot.NoTax()));
        Should.Throw<ArgumentOutOfRangeException>(() => invoice.AddLine("Invalid", 1, 100, 101, TaxSnapshot.NoTax()));
        Should.Throw<ArgumentOutOfRangeException>(() => TaxSnapshot.ExplicitRate("INVALID", 10_001));
    }

    private static Invoice CreateDraft() => Invoice.CreateDraft(
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        BillingAccountOwnerType.Tenant,
        Guid.CreateVersion7(),
        "NGN",
        2,
        FinancialDocumentSourceType.ExternalBusinessOperation,
        externalSourceId: Guid.CreateVersion7().ToString("N"));
}
