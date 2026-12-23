using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Infrastructure.FinancialDocuments;
using Shouldly;
using System.Text;
using System.Text.RegularExpressions;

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
            "Société Ọlá",
            "12 Rue de l’Église\nDeuxième étage",
            new string('W', 240),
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
        var pdf = Encoding.Latin1.GetString(result.Content);
        Regex.Matches(pdf, @"/Type\s*/Page\b").Count.ShouldBeGreaterThan(1);
        pdf.ShouldContain("/ToUnicode");
        result.FileName.ShouldBe("invoice-INV-2026-0001.pdf");
        SaveSample(result.FileName, result.Content);
    }

    [Fact]
    public void RenderAVerifiedReceiptWithAnEmbeddedUnicodeFont()
    {
        var now = DateTimeOffset.Parse("2026-12-23T10:00:00Z");
        var party = new DocumentPartyReadModel("Société Ọlá", "12 Rue de l’Église", null, "Montréal", null, null, "CA",
            "client@example.test", null, "TAX-123");
        var payment = new FinancialDocumentPaymentReadModel(Guid.NewGuid(), "Example Payments", PaymentMethodType.Card,
            "PAY-" + new string('W', 150), "internal-provider-reference", now);
        var summary = new ReceiptListItemReadModel(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            BillingAccountOwnerType.Stakeholder, "RCT-001", ReceiptSource.WalletTopUp, "Wallet funding", party.Name, party.Email,
            "JPY", 0, 2000m, now, now, payment, null, null, null);
        var result = new SkiaFinancialDocumentPdfRenderer().RenderReceipt(new ReceiptDetailReadModel(summary, party, party, "", null, 1));
        var pdf = Encoding.Latin1.GetString(result.Content);
        Regex.Matches(pdf, @"/Type\s*/Page\b").Count.ShouldBe(1);
        pdf.ShouldContain("/ToUnicode");
        SaveSample(result.FileName, result.Content);
    }

    private static void SaveSample(string name, byte[] content)
    {
        // Optional output for visual and text inspection on the target runtime.
        if (Environment.GetEnvironmentVariable("FINANCIAL_DOCUMENT_PDF_TEST_OUTPUT") is { Length: > 0 } directory)
        {
            File.WriteAllBytes(Path.Combine(directory, name), content);
        }
    }
}
