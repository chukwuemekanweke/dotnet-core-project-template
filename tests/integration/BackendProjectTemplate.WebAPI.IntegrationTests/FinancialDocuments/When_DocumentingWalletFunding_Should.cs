using BackendProjectTemplate.Application.FinancialDocuments.Features.ReconcileFinancialDocuments;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.Payments.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_DocumentingWalletFunding_Should(ContainersFixture fixture)
    : FinancialDocumentWorkflowIntegrationTestBase(fixture)
{
    [Fact]
    public async Task IssueOneReceiptAndNoInvoiceAfterTheCreditCommits()
    {
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);

        await ProcessPaymentAsync(paymentId);
        await ProcessPaymentAsync(paymentId);

        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        receipt.BillingAccountId.ShouldBe(StakeholderAccountId);
        receipt.RelatedInvoiceId.ShouldBeNull();
        receipt.Issuer.Name.ShouldBe(TenantIssuerName);
        (await CountInvoicesAsync()).ShouldBe(0);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
        (await CountOutboxAsync(".ReceiptIssued", receipt.Id)).ShouldBe(1);
    }

    [Fact]
    public async Task IssueNoReceiptWithoutTheWalletCredit()
    {
        var paymentId = await CreateUncreditedTopUpAsync(PaymentStatus.Succeeded);

        await ProcessPaymentAsync(paymentId);

        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task IssueNothingForUnderpaidTopUps()
    {
        var paymentId = await CreateUncreditedTopUpAsync(PaymentStatus.Underpaid);

        await ProcessPaymentAsync(paymentId);

        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
        (await CountTenantReceiptsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task RejectAWalletReceiptWithoutCreditInTheDatabase()
    {
        var paymentId = await CreateUncreditedTopUpAsync(PaymentStatus.Succeeded);

        var exception = await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => ExecuteAsync(async db =>
        {
            var payment = await db.PaymentTransactions.AsNoTracking().SingleAsync(item => item.Id == paymentId);
            var account = await db.BillingAccounts.AsNoTracking().SingleAsync(item => item.Id == StakeholderAccountId);
            var currency = await db.Currencies.AsNoTracking().SingleAsync(item => item.Id == payment.CurrencyId);
            var evidence = VerifiedSettlementEvidence.FromSucceededPayment(
                payment, FinancialDocumentCurrency.FromReferenceData(currency), account, null);
            db.Receipts.Add(Receipt.IssueForVerifiedPayment(
                evidence, "2026", 1, DateTimeOffset.UtcNow, Party("Issuer"), Party("Recipient"),
                ReceiptIssuancePurpose.OriginalVerifiedPayment, null));
            await db.SaveChangesAsync();
        }));

        exception.InnerException.ShouldBeOfType<DbUpdateException>().InnerException.ShouldBeOfType<Npgsql.PostgresException>();
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ReRequestOnlyEligiblePaymentsDuringReconciliation()
    {
        var eligiblePaymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);
        var foreignPaymentId = await CreateWalletTopUpAsync(ForeignTenantId, ForeignStakeholderId);

        await ReconcileAsync();
        (await CountOutboxAsync(".GenerateFinancialDocumentsForPaymentCommand", eligiblePaymentId)).ShouldBe(1);
        (await CountOutboxAsync(".GenerateFinancialDocumentsForPaymentCommand", foreignPaymentId)).ShouldBe(0);

        await ProcessPaymentAsync(eligiblePaymentId);
        await ReconcileAsync();
        (await CountOutboxAsync(".GenerateFinancialDocumentsForPaymentCommand", eligiblePaymentId)).ShouldBe(1);
    }

    [Fact]
    public async Task NotReRequestHistoricalPaymentsDuringReconciliation()
    {
        await ConfigureTenantAsync(enabled: true, DateTimeOffset.UtcNow.AddDays(1));
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);

        await ReconcileAsync();

        (await CountOutboxAsync(".GenerateFinancialDocumentsForPaymentCommand", paymentId)).ShouldBe(0);
    }

    private async Task ReconcileAsync()
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<FinancialDocumentReconciliationService>()
            .HandleAsync(TimeSpan.FromDays(1), TimeSpan.Zero, 500, CancellationToken.None);
    }

    private async Task<Guid> CreateUncreditedTopUpAsync(PaymentStatus status)
    {
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"),
            PaymentIntent.WalletTopUp,
            Guid.CreateVersion7(),
            5_000m,
            NairaId,
            CountryId,
            Guid.CreateVersion7(),
            StakeholderId,
            TenantId);
        var completedAtUtc = DateTimeOffset.UtcNow.AddMinutes(-5);
        if (status == PaymentStatus.Succeeded)
        {
            Succeed(payment, completedAtUtc);
        }
        else
        {
            payment.MarkInitiated($"provider-{payment.Id:N}", null, completedAtUtc.AddHours(1), null);
            payment.MarkUnderpaid(payment.ProviderReference, 4_000m, "underpaid", completedAtUtc);
        }

        await ExecuteAsync(async db =>
        {
            db.PaymentTransactions.Add(payment);
            await db.SaveChangesAsync();
        });
        return payment.Id;
    }
}
