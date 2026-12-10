using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_IssuingReceipt_WithChangedPurpose_Should(ContainersFixture fixture)
    : FinancialDocumentIntegrationTestBase(fixture)
{
    [Fact]
    public async Task KeepOneOriginalReceiptPerPayment()
    {
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);
        var original = (await IssueReceiptAsync(paymentId)).ShouldNotBeNull();

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() =>
            IssueReceiptAsync(paymentId, purpose: (ReceiptIssuancePurpose)2));
        await Should.ThrowAsync<ReceiptIssuanceConflictException>(() => IssueReceiptAsync(paymentId, issuerName: "Other issuer"));
        (await IssueReceiptAsync(paymentId)).ShouldNotBeNull().ReceiptId.ShouldBe(original.ReceiptId);

        // A second original receipt saved directly through EF hits the database uniqueness guarantee.
        await ExecuteAsync(async db =>
        {
            var receipt = await db.Receipts.AsNoTracking().SingleAsync(item => item.Id == original.ReceiptId);
            var payment = await db.PaymentTransactions.AsNoTracking().SingleAsync(item => item.Id == paymentId);
            var account = await db.BillingAccounts.AsNoTracking().SingleAsync(item => item.Id == receipt.BillingAccountId);
            var currency = await db.Currencies.AsNoTracking().SingleAsync(item => item.Id == payment.CurrencyId);
            var evidence = VerifiedSettlementEvidence.FromSucceededPayment(
                payment, FinancialDocumentCurrency.FromReferenceData(currency), account, null);
            db.Receipts.Add(Receipt.IssueForVerifiedPayment(
                evidence, receipt.NumberSeries, receipt.NumberSequence + 100, DateTimeOffset.UtcNow,
                Party("Issuer"), Party("Recipient"), ReceiptIssuancePurpose.OriginalVerifiedPayment, null));
            await Should.ThrowAsync<ReceiptAlreadyIssuedException>(() => db.SaveChangesAsync());
        });

        // Raw SQL cannot introduce another purpose for the same payment either.
        await ExecuteAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                CREATE TEMP TABLE receipt_purpose_copy ON COMMIT DROP AS
                SELECT * FROM financial_documents."Receipts" WHERE "Id" = {original.ReceiptId}
                """);
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE receipt_purpose_copy
                SET "Id" = gen_random_uuid(), "IssuancePurpose" = 2,
                    "NumberSequence" = "NumberSequence" + 1000,
                    "PublicNumber" = "PublicNumber" || '-X'
                """);
            var exception = await Should.ThrowAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                """INSERT INTO financial_documents."Receipts" SELECT * FROM receipt_purpose_copy"""));
            exception.SqlState.ShouldBeOneOf(PostgresErrorCodes.CheckViolation, PostgresErrorCodes.IntegrityConstraintViolation);
        });

        (await CountReceiptsAsync(paymentId)).ShouldBe(1);
    }
}
