using BackendProjectTemplate.Domain.FinancialDocuments;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_SettlingInvoices_WithAnotherPurchasePayment_Should(ContainersFixture fixture)
    : FinancialDocumentIntegrationTestBase(fixture)
{
    [Fact]
    public async Task SettleEachInvoiceOnlyWithItsOwnPurchasePaymentUnderConcurrency()
    {
        var (purchaseA, paymentA) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var (purchaseB, paymentB) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceA = await CreateSubscriptionDraftAsync(purchaseA);
        var invoiceB = await CreateSubscriptionDraftAsync(purchaseB);
        await IssueInvoiceAsync(invoiceA);
        await IssueInvoiceAsync(invoiceB);

        var receipts = await Task.WhenAll(IssueReceiptAsync(paymentB), IssueReceiptAsync(paymentA));

        receipts.ShouldAllBe(receipt => receipt != null && !receipt.AlreadyExisted);
        var invoices = await QueryAsync(db => db.Invoices.AsNoTracking()
            .Where(item => item.Id == invoiceA || item.Id == invoiceB)
            .ToDictionaryAsync(item => item.Id, item => item.SettlementPaymentTransactionId));
        invoices[invoiceA].ShouldBe(paymentA);
        invoices[invoiceB].ShouldBe(paymentB);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(2);
    }

    [Fact]
    public async Task RejectDirectSettlementWithAnotherPurchasePaymentInTheDatabase()
    {
        var (purchaseA, _) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var (_, paymentB) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceA = await CreateSubscriptionDraftAsync(purchaseA);
        await IssueInvoiceAsync(invoiceA);

        // Tracked EF fabrication: rejected by the SaveChanges guard before reaching the database.
        await ExecuteAsync(async db =>
        {
            var invoice = await db.Invoices.SingleAsync(item => item.Id == invoiceA);
            var entry = db.Entry(invoice);
            var now = DateTimeOffset.UtcNow;
            entry.Property(item => item.Status).CurrentValue = InvoiceStatus.Paid;
            entry.Property(item => item.SettlementPaymentTransactionId).CurrentValue = paymentB;
            entry.Property(item => item.PaidAtUtc).CurrentValue = now;
            entry.Property(item => item.LastStatusTransitionAtUtc).CurrentValue = now;
            await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => db.SaveChangesAsync());
        });

        // Raw SQL bypasses EF entirely: the schema itself must refuse it.
        await ExecuteAsync(async db =>
        {
            var exception = await Should.ThrowAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE financial_documents."Invoices"
                SET "Status" = 3, "SettlementPaymentTransactionId" = {paymentB},
                    "PaidAtUtc" = NOW(), "LastStatusTransitionAtUtc" = NOW()
                WHERE "Id" = {invoiceA}
                """));
            exception.SqlState.ShouldBeOneOf(PostgresErrorCodes.CheckViolation, PostgresErrorCodes.IntegrityConstraintViolation);
        });

        (await IssueReceiptAsync(paymentB)).ShouldNotBeNull();
        var stored = await QueryAsync(db => db.Invoices.AsNoTracking().SingleAsync(item => item.Id == invoiceA));
        stored.Status.ShouldBe(InvoiceStatus.Issued);
        stored.SettlementPaymentTransactionId.ShouldBeNull();
    }

    [Fact]
    public async Task RejectSettlingWithAPendingSourcePayment()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId, succeeded: false);
        var invoiceId = await CreateSubscriptionDraftAsync(purchaseId);
        await IssueInvoiceAsync(invoiceId);

        (await IssueReceiptAsync(paymentId)).ShouldBeNull();
        await ExecuteAsync(async db =>
        {
            var invoice = await db.Invoices.SingleAsync(item => item.Id == invoiceId);
            var entry = db.Entry(invoice);
            var now = DateTimeOffset.UtcNow;
            entry.Property(item => item.Status).CurrentValue = InvoiceStatus.Paid;
            entry.Property(item => item.SettlementPaymentTransactionId).CurrentValue = paymentId;
            entry.Property(item => item.PaidAtUtc).CurrentValue = now.AddSeconds(-1);
            entry.Property(item => item.LastStatusTransitionAtUtc).CurrentValue = now;
            await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => db.SaveChangesAsync());
        });

        (await QueryAsync(db => db.Invoices.AsNoTracking().SingleAsync(item => item.Id == invoiceId)))
            .Status.ShouldBe(InvoiceStatus.Issued);
        (await CountReceiptsAsync(paymentId)).ShouldBe(0);
    }
}
