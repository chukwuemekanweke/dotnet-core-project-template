using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Infrastructure.FinancialDocuments;
using Shouldly;
using System.Text;

namespace BackendProjectTemplate.Infrastructure.UnitTests.FinancialDocuments;

public sealed class When_RenderingFinancialDocumentPdfs_Should
{
    [Fact]
    public void ProduceAValidMultipageInvoiceFromPersistedSnapshots()
    {
        var id = Guid.CreateVersion7();
        var summary = new InvoiceListItemReadModel(
            id,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            BillingAccountOwnerType.Stakeholder,
            "INV/2026/0001",
            InvoiceStatus.Issued,
            FinancialDocumentSourceType.SubscriptionPurchase,
            "Annual subscription",
            "A very long customer name",
            "customer@example.test",
            "NGN",
            2,
            1000m,
            0m,
            75m,
            1075m,
            DateTimeOffset.Parse("2026-12-23T10:00:00Z"),
            DateTimeOffset.Parse("2027-01-06T10:00:00Z"),
            null,
            null,
            null,
            null,
            null);
        var party = new DocumentPartyReadModel(
            "Snapshot party",
            null,
            null,
            null,
            null,
            null,
            "NG",
            "customer@example.test",
            null,
            null);
        var lines = Enumerable.Range(1, 100)
            .Select(sequence => new InvoiceLineReadModel(
                sequence,
                $"Line {sequence} with enough descriptive content to exercise wrapping and pagination",
                1m,
                10m,
                0m,
                10m,
                TaxPolicyType.ExplicitRate,
                "VAT",
                7.5m,
                0.75m,
                10.75m))
            .ToArray();
        var invoice = new InvoiceDetailReadModel(
            summary,
            party,
            party,
            lines,
            "Customer",
            null,
            null,
            null,
            null,
            null,
            null,
            DateTimeOffset.Parse("2026-12-23T10:00:00Z"),
            1);

        var result = new SkiaFinancialDocumentPdfRenderer().RenderInvoice(invoice);

        Encoding.ASCII.GetString(result.Content, 0, 5).ShouldBe("%PDF-");
        result.Content.Length.ShouldBeGreaterThan(1000);
        result.FileName.ShouldBe("invoice-INV-2026-0001.pdf");
    }
}
