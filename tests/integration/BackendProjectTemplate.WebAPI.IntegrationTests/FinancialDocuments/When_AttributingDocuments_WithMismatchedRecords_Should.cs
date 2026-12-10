using BackendProjectTemplate.Application.FinancialDocuments.Sources;
using BackendProjectTemplate.Domain.FinancialDocuments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_AttributingDocuments_WithMismatchedRecords_Should(ContainersFixture fixture)
    : FinancialDocumentIntegrationTestBase(fixture)
{
    [Fact]
    public async Task RejectMismatchedInvoiceSourcesThroughTheVerifier()
    {
        var (purchaseId, _) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var (foreignPurchaseId, _) = await CreatePurchaseAsync(ForeignTenantId, ForeignAccountId, ForeignStakeholderId);

        (await VerifyAsync(TenantId, ForeignAccountId, NairaId, purchaseId))
            .Failure.ShouldBe(InvoiceSourceVerificationFailure.BillingAccountNotFound);
        (await VerifyAsync(TenantId, OtherStakeholderAccountId, NairaId, purchaseId))
            .Failure.ShouldBe(InvoiceSourceVerificationFailure.SourceMismatch);
        (await VerifyAsync(TenantId, StakeholderAccountId, DollarId, purchaseId))
            .Failure.ShouldBe(InvoiceSourceVerificationFailure.SourceMismatch);
        (await VerifyAsync(TenantId, StakeholderAccountId, NairaId, foreignPurchaseId))
            .Failure.ShouldBe(InvoiceSourceVerificationFailure.SubscriptionPurchaseNotFound);
        (await VerifyAsync(TenantId, StakeholderAccountId, NairaId, purchaseId)).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task RejectCrossTenantAndCrossStakeholderReceipts()
    {
        var foreignTopUp = await CreateWalletTopUpAsync(ForeignTenantId, ForeignStakeholderId);
        var otherStakeholderTopUp = await CreateWalletTopUpAsync(TenantId, OtherStakeholderId);

        (await IssueReceiptAsync(foreignTopUp)).ShouldBeNull();
        (await IssueReceiptAsync(foreignTopUp, ForeignAccountId)).ShouldBeNull();
        (await IssueReceiptAsync(otherStakeholderTopUp)).ShouldBeNull();
        (await IssueReceiptAsync(otherStakeholderTopUp, TenantAccountId)).ShouldBeNull();
        (await CountReceiptsAsync(foreignTopUp)).ShouldBe(0);
        (await CountReceiptsAsync(otherStakeholderTopUp)).ShouldBe(0);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(0);
    }

    [Theory]
    [InlineData("account")]
    [InlineData("tenant")]
    [InlineData("currency")]
    [InlineData("payment")]
    public async Task RejectMismatchedCompositeReferencesInTheDatabase(string mismatch)
    {
        var (purchaseA, _) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var (purchaseB, paymentB) = await CreatePurchaseAsync(TenantId, OtherStakeholderAccountId, OtherStakeholderId);
        var (purchaseC, paymentC) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var draftId = await CreateSubscriptionDraftAsync(purchaseA);

        // Each copy is a draft that differs from a valid row in exactly one relationship. Purchase C belongs to
        // the same billing account and has no invoice yet, so only the composite foreign keys can reject it.
        var assignment = mismatch switch
        {
            "account" => $"\"SubscriptionPurchaseId\" = '{purchaseB}', \"SourcePaymentTransactionId\" = '{paymentB}'",
            "tenant" => $"\"TenantId\" = '{ForeignTenantId}'",
            "currency" => $"\"SubscriptionPurchaseId\" = '{purchaseC}', \"SourcePaymentTransactionId\" = '{paymentC}', \"CurrencyId\" = '{DollarId}'",
            _ => $"\"SubscriptionPurchaseId\" = '{purchaseC}', \"SourcePaymentTransactionId\" = '{paymentB}'"
        };

        await ExecuteAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                CREATE TEMP TABLE invoice_copy ON COMMIT DROP AS
                SELECT * FROM financial_documents."Invoices" WHERE "Id" = {draftId}
                """);
#pragma warning disable EF1002 // The assignment is built from test-generated identifiers only.
            await db.Database.ExecuteSqlRawAsync($"UPDATE invoice_copy SET \"Id\" = gen_random_uuid(), {assignment}");
#pragma warning restore EF1002
            var exception = await Should.ThrowAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                """INSERT INTO financial_documents."Invoices" SELECT * FROM invoice_copy"""));
            exception.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
        });
    }

    private async Task<InvoiceSourceVerification> VerifyAsync(Guid tenantId, Guid accountId, Guid currencyId, Guid purchaseId)
    {
        using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<InvoiceSourceVerifier>().VerifyAsync(
            new InvoiceSourceRequest(tenantId, accountId, currencyId, FinancialDocumentSourceType.SubscriptionPurchase, purchaseId, null),
            CancellationToken.None);
    }
}
