using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_PersistingFinancialDocuments_Should(ContainersFixture fixture)
    : FinancialDocumentIntegrationTestBase(fixture)
{
    [Fact]
    public async Task RoundTripSettledSubscriptionInvoiceAndReceipt()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceId = await CreateSubscriptionDraftAsync(purchaseId);

        var issued = await IssueInvoiceAsync(invoiceId);
        var receipt = (await IssueReceiptAsync(paymentId)).ShouldNotBeNull();

        issued.PublicNumber.ShouldStartWith("INV-");
        receipt.AlreadyExisted.ShouldBeFalse();
        var invoice = await QueryAsync(db => db.Invoices.AsNoTracking().Include(item => item.Lines).SingleAsync(item => item.Id == invoiceId));
        var payment = await QueryAsync(db => db.PaymentTransactions.AsNoTracking().SingleAsync(item => item.Id == paymentId));
        var storedReceipt = await QueryAsync(db => db.Receipts.AsNoTracking().SingleAsync(item => item.Id == receipt.ReceiptId));
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.GrandTotal.ShouldBe(PlanPriceMajorUnits);
        invoice.SourcePaymentTransactionId.ShouldBe(paymentId);
        invoice.SettlementPaymentTransactionId.ShouldBe(paymentId);
        invoice.PaidAtUtc.ShouldBe(payment.CompletedAtUtc);
        invoice.Lines.ShouldHaveSingleItem().Total.ShouldBe(PlanPriceMajorUnits);
        storedReceipt.RelatedInvoiceId.ShouldBe(invoiceId);
        storedReceipt.AmountReceived.ShouldBe(PlanPriceMajorUnits);
        storedReceipt.CurrencyCode.ShouldBe("NGN");
        storedReceipt.IssuancePurpose.ShouldBe(ReceiptIssuancePurpose.OriginalVerifiedPayment);
        storedReceipt.MonetaryRepresentationVersion.ShouldBe(1);
        storedReceipt.VerifiedPaymentAtUtc.ShouldBe(payment.CompletedAtUtc!.Value);
        storedReceipt.Issuer.Name.ShouldBe("Issuer");

        (await IssueReceiptAsync(paymentId)).ShouldNotBeNull().ReceiptId.ShouldBe(receipt.ReceiptId);
        (await CountReceiptsAsync(paymentId)).ShouldBe(1);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
    }

    [Fact]
    public async Task RejectTrackedMutationsOfIssuedDocuments()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceId = await CreateSubscriptionDraftAsync(purchaseId);
        await IssueInvoiceAsync(invoiceId);
        var receiptId = (await IssueReceiptAsync(paymentId)).ShouldNotBeNull().ReceiptId;

        await RejectAsync(async db =>
        {
            var invoice = await db.Invoices.SingleAsync(item => item.Id == invoiceId);
            db.Entry(invoice).Property(item => item.GrandTotal).CurrentValue = 1m;
        });
        await RejectAsync(async db =>
        {
            var invoice = await db.Invoices.SingleAsync(item => item.Id == invoiceId);
            db.Entry(invoice.Issuer!).Property(item => item.Name).CurrentValue = "Changed issuer";
        });
        await RejectAsync(async db =>
        {
            var invoice = await db.Invoices.SingleAsync(item => item.Id == invoiceId);
            db.Entry(invoice).Reference(item => item.Recipient).CurrentValue = DocumentPartySnapshot.Create("Replacement", "NG");
        });
        await RejectAsync(async db =>
        {
            var line = await db.InvoiceLines.SingleAsync(item => item.InvoiceId == invoiceId);
            db.Entry(line).Property(item => item.Description).CurrentValue = "Changed line";
        });
        await RejectAsync(async db =>
        {
            var line = await db.InvoiceLines.SingleAsync(item => item.InvoiceId == invoiceId);
            db.Entry(line.Tax).Property(item => item.Code).CurrentValue = "CHANGED_TAX";
        });
        await RejectAsync(async db =>
        {
            var line = await db.InvoiceLines.SingleAsync(item => item.InvoiceId == invoiceId);
            db.InvoiceLines.Remove(line);
        });
        await RejectAsync(async db =>
        {
            var invoice = await db.Invoices.SingleAsync(item => item.Id == invoiceId);
            db.Entry(invoice).Property(item => item.Status).CurrentValue = InvoiceStatus.Void;
        });
        await RejectAsync(async db => db.Invoices.Remove(await db.Invoices.SingleAsync(item => item.Id == invoiceId)));
        await RejectAsync(async db =>
        {
            var receipt = await db.Receipts.SingleAsync(item => item.Id == receiptId);
            db.Entry(receipt).Property(item => item.AmountReceived).CurrentValue = 1m;
        });
        await RejectAsync(async db => db.Receipts.Remove(await db.Receipts.SingleAsync(item => item.Id == receiptId)));

        var stored = await QueryAsync(db => db.Invoices.AsNoTracking().IgnoreQueryFilters().SingleAsync(item => item.Id == invoiceId));
        stored.Status.ShouldBe(InvoiceStatus.Paid);
        stored.GrandTotal.ShouldBe(PlanPriceMajorUnits);
        stored.IsDeleted.ShouldBeFalse();
    }

    private Task RejectAsync(Func<AppDbContext, Task> mutate) =>
        ExecuteAsync(async db =>
        {
            await mutate(db);
            await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => db.SaveChangesAsync());
        });
}
