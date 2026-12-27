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

        var result = RenderInvoice(
            invoice,
            DateTimeOffset.Parse("2026-12-23T10:00:00Z"));

        Encoding.ASCII.GetString(result, 0, 5).ShouldBe("%PDF-");
        var pdf = Encoding.Latin1.GetString(result);
        Regex.Matches(pdf, @"/Type\s*/Page\b").Count.ShouldBeGreaterThan(1);
        pdf.ShouldContain("/ToUnicode");
        SaveSample("invoice-INV-2026-0001.pdf", result);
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
        var result = RenderReceipt(new ReceiptDetailReadModel(summary, party, party, "", null, 1));
        var pdf = Encoding.Latin1.GetString(result);
        Regex.Matches(pdf, @"/Type\s*/Page\b").Count.ShouldBe(1);
        pdf.ShouldContain("/ToUnicode");
        SaveSample("receipt-RCT-001.pdf", result);
    }

    [Fact]
    public void KeepHighPrecisionMonetaryValuesInsideAdaptiveSummaryPanels()
    {
        var now = DateTimeOffset.Parse("2026-12-23T10:00:00Z");
        const decimal highValue = 999999999999999999999999.9999m;
        var party = new DocumentPartyReadModel(
            "High Value Customer", "1 Treasury Way", null, "Lagos", null, null, "NG",
            "treasury@example.test", null, null);
        var invoiceSummary = new InvoiceListItemReadModel(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), BillingAccountOwnerType.Tenant,
            "INV-HIGH", InvoiceStatus.Issued, FinancialDocumentSourceType.SubscriptionRenewal, "High value renewal",
            party.Name, party.Email, "KWD", 4, highValue, 0.0001m, 0m, highValue - 0.0001m,
            now.AddDays(-10), now.AddDays(-1), null, null, null, null, null);
        var invoice = new InvoiceDetailReadModel(
            invoiceSummary, party, party,
            [new InvoiceLineReadModel(1, "High value service", 1m, highValue, 0.0001m, highValue - 0.0001m,
                TaxPolicyType.ExplicitRate, "ZERO", 0m, 0m, highValue - 0.0001m)],
            "High Value Customer", null, null, null, null, null, null, now, 1);

        var invoicePdf = RenderInvoice(invoice, now);

        Encoding.ASCII.GetString(invoicePdf, 0, 5).ShouldBe("%PDF-");
        Regex.Matches(Encoding.Latin1.GetString(invoicePdf), @"/Type\s*/Page\b").Count.ShouldBe(1);
        SaveSample("high-value-overdue-invoice.pdf", invoicePdf);

        var payment = new FinancialDocumentPaymentReadModel(
            Guid.CreateVersion7(), "Example Payments", PaymentMethodType.BankTransfer,
            "HIGH-VALUE-PAYMENT", "provider-reference", now);
        var receiptSummary = new ReceiptListItemReadModel(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), BillingAccountOwnerType.Tenant,
            "RCT-HIGH", ReceiptSource.WalletTopUp, "High value receipt", party.Name, party.Email,
            "KWD", 4, highValue, now, now, payment, null, null, null);
        var receiptPdf = RenderReceipt(
            new ReceiptDetailReadModel(receiptSummary, party, party, "", null, 1));

        Encoding.ASCII.GetString(receiptPdf, 0, 5).ShouldBe("%PDF-");
        Regex.Matches(Encoding.Latin1.GetString(receiptPdf), @"/Type\s*/Page\b").Count.ShouldBe(1);
        SaveSample("high-value-receipt.pdf", receiptPdf);
    }

    [Theory]
    [InlineData(InvoiceStatus.Paid, "paid-invoice.pdf")]
    [InlineData(InvoiceStatus.Void, "voided-invoice.pdf")]
    public void PreserveTerminalInvoicePresentation(InvoiceStatus status, string sampleName)
    {
        var now = DateTimeOffset.Parse("2026-12-23T10:00:00Z");
        var party = new DocumentPartyReadModel(
            "Customer", "1 Main Street", null, "Lagos", null, null, "NG", "customer@example.test", null, null);
        var summary = new InvoiceListItemReadModel(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), BillingAccountOwnerType.Stakeholder,
            sampleName, status, FinancialDocumentSourceType.SubscriptionPurchase, "Subscription", party.Name, party.Email,
            "NGN", 2, 1000m, 50m, 71.25m, 1021.25m, now.AddDays(-2), now.AddDays(-1),
            status == InvoiceStatus.Paid ? now : null,
            status == InvoiceStatus.Void ? now : null,
            null, null, null);
        var invoice = new InvoiceDetailReadModel(summary, party, party, [], "Customer", null, null, null, null, null, null, now, 1);

        var result = RenderInvoice(invoice, now);

        Encoding.ASCII.GetString(result, 0, 5).ShouldBe("%PDF-");
        SaveSample(sampleName, result);
    }

    private static byte[] RenderInvoice(InvoiceDetailReadModel invoice, DateTimeOffset evaluationInstantUtc)
    {
        using var destination = new MemoryStream();
        new SkiaFinancialDocumentPdfRenderer().RenderInvoice(
            invoice,
            evaluationInstantUtc,
            destination,
            CancellationToken.None);
        return destination.ToArray();
    }

    private static byte[] RenderReceipt(ReceiptDetailReadModel receipt)
    {
        using var destination = new MemoryStream();
        new SkiaFinancialDocumentPdfRenderer().RenderReceipt(receipt, destination, CancellationToken.None);
        return destination.ToArray();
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
