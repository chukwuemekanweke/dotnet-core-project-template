using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_IssuingReceipts_Concurrently_Should(ContainersFixture fixture)
    : FinancialDocumentIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnOneReceiptForParallelEquivalentRequests()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceId = await CreateSubscriptionDraftAsync(purchaseId);
        await IssueInvoiceAsync(invoiceId);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => IssueReceiptAsync(paymentId)));

        results.Select(result => result.ShouldNotBeNull().ReceiptId).Distinct().ShouldHaveSingleItem();
        results.Count(result => !result!.AlreadyExisted).ShouldBe(1);
        await AssertSingleSettlementAsync(paymentId, invoiceId);
    }

    [Fact]
    public async Task RecoverTheCommittedWinnerAfterLosingTheRace()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceId = await CreateSubscriptionDraftAsync(purchaseId);
        await IssueInvoiceAsync(invoiceId);

        var result = await RaceAgainstUncommittedWinnerAsync(paymentId, purchaseId, winnerIssuer: "Issuer");

        var winner = await QueryAsync(db => db.Receipts.AsNoTracking().SingleAsync(item => item.PaymentTransactionId == paymentId));
        result.ShouldNotBeNull().ReceiptId.ShouldBe(winner.Id);
        result.AlreadyExisted.ShouldBeTrue();
        await AssertSingleSettlementAsync(paymentId, invoiceId);
    }

    [Fact]
    public async Task FailSafelyWhenTheWinnerHasDifferentDetails()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var invoiceId = await CreateSubscriptionDraftAsync(purchaseId);
        await IssueInvoiceAsync(invoiceId);

        await Should.ThrowAsync<ReceiptIssuanceConflictException>(() =>
            RaceAgainstUncommittedWinnerAsync(paymentId, purchaseId, winnerIssuer: "Different issuer"));

        await AssertSingleSettlementAsync(paymentId, invoiceId);
    }

    [Fact]
    public async Task IssueDistinctReceiptsForDistinctPaymentsInParallel()
    {
        var paymentIds = new List<Guid>();
        for (var index = 0; index < 4; index++)
        {
            paymentIds.Add(await CreateWalletTopUpAsync(TenantId, StakeholderId, 5_000m + index));
        }

        var results = await Task.WhenAll(paymentIds.Select(paymentId => IssueReceiptAsync(paymentId)));

        results.Select(result => result.ShouldNotBeNull().PublicNumber).Distinct().Count().ShouldBe(4);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(4);
        var description = await QueryAsync(db => db.Receipts.AsNoTracking()
            .Where(item => item.PaymentTransactionId == paymentIds[0]).Select(item => item.Description).SingleAsync());
        description.ShouldBe("Payment received for wallet top-up");
    }

    /// <summary>
    /// Holds a complete receipt issuance open in one transaction, starts the handler in a second context so it
    /// reads "no receipt yet" and blocks on the same rows, then commits the first transaction. The handler must
    /// roll back, discard its tracked state and resolve against the committed winner.
    /// </summary>
    private async Task<Application.FinancialDocuments.Features.IssueReceipt.IssueReceiptResult?> RaceAgainstUncommittedWinnerAsync(
        Guid paymentId,
        Guid purchaseId,
        string winnerIssuer)
    {
        using var winnerScope = CreateScope();
        var db = winnerScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var allocator = winnerScope.ServiceProvider.GetRequiredService<IFinancialDocumentNumberAllocator>();
        var payment = await db.PaymentTransactions.AsNoTracking().SingleAsync(item => item.Id == paymentId);
        var account = await db.BillingAccounts.AsNoTracking().SingleAsync(item => item.Id == StakeholderAccountId);
        var purchase = await db.Set<SubscriptionPurchase>().AsNoTracking().SingleAsync(item => item.Id == purchaseId);
        var currency = await db.Currencies.AsNoTracking().SingleAsync(item => item.Id == payment.CurrencyId);
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(
            payment, FinancialDocumentCurrency.FromReferenceData(currency), account, purchase);
        var invoice = await db.Invoices.SingleAsync(item => item.SubscriptionPurchaseId == purchaseId);
        var now = DateTimeOffset.UtcNow;

        await using var transaction = await ((IUnitOfWork)db).BeginTransactionAsync(CancellationToken.None);
        var sequence = await allocator.AllocateAsync(TenantId, FinancialDocumentType.Receipt, now.Year.ToString(), CancellationToken.None);
        invoice.RecordFullSettlement(evidence, now);
        db.Receipts.Add(Receipt.IssueForVerifiedPayment(
            evidence, now.Year.ToString(), sequence, now, Party(winnerIssuer), Party("Recipient"),
            ReceiptIssuancePurpose.OriginalVerifiedPayment, invoice));
        await db.SaveChangesAsync();

        var loser = IssueReceiptAsync(paymentId);
        await Task.Delay(TimeSpan.FromMilliseconds(750));
        loser.IsCompleted.ShouldBeFalse("the competing issuance should be blocked on the uncommitted winner");
        await transaction.CommitAsync(CancellationToken.None);
        return await loser;
    }

    private async Task AssertSingleSettlementAsync(Guid paymentId, Guid invoiceId)
    {
        (await CountReceiptsAsync(paymentId)).ShouldBe(1);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
        var invoice = await QueryAsync(db => db.Invoices.AsNoTracking().SingleAsync(item => item.Id == invoiceId));
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(paymentId);
        (await QueryAsync(db => db.Invoices.AsNoTracking().CountAsync(item => item.SettlementPaymentTransactionId == paymentId)))
            .ShouldBe(1);
    }
}
