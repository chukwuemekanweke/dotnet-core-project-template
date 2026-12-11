using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_DocumentingSubscriptionPurchasePayment_Should(ContainersFixture fixture)
    : FinancialDocumentWorkflowIntegrationTestBase(fixture)
{
    [Fact]
    public async Task IssueOnePaidInvoiceAndOneReceiptEvenWhenActivationHasNotHappened()
    {
        var expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId, StakeholderAccountId, StakeholderId, expiresAtUtc: expiresAtUtc);

        await ProcessPaymentAsync(paymentId);
        await ProcessPaymentAsync(paymentId);

        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(paymentId);
        invoice.DueAtUtc!.Value.ShouldBe(expiresAtUtc, TimeSpan.FromMilliseconds(1));
        invoice.Issuer!.Name.ShouldBe(TenantIssuerName);
        invoice.TaxAmount.ShouldBe(0m);
        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        receipt.RelatedInvoiceId.ShouldBe(invoice.Id);
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
        (await CountOutboxAsync(".InvoiceIssued", invoice.Id)).ShouldBe(1);
        (await CountOutboxAsync(".ReceiptIssued", receipt.Id)).ShouldBe(1);

        // Documents describe the paid purchase; the subscription itself was never activated here.
        var status = await QueryAsync(db => db.Subscriptions.IgnoreQueryFilters()
            .Where(item => item.BillingAccountId == StakeholderAccountId).Select(item => item.Status).SingleAsync());
        status.ShouldBe(SubscriptionStatus.Pending);
    }

    [Fact]
    public async Task KeepOriginalExpiryAsDueDateWhenProcessedAfterIt()
    {
        var expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId, StakeholderAccountId, StakeholderId,
            completedAtUtc: expiresAtUtc.AddMinutes(-5), expiresAtUtc: expiresAtUtc);

        await ProcessPaymentAsync(paymentId);

        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.DueAtUtc!.Value.ShouldBe(expiresAtUtc, TimeSpan.FromMilliseconds(1));
        invoice.IssuedAtUtc!.Value.ShouldBeGreaterThan(invoice.DueAtUtc.Value);
    }

    [Fact]
    public async Task IssueNothingForUnsuccessfulPayment()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId, succeeded: false);

        await ProcessPaymentAsync(paymentId);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task IssueNothingForPaymentsBeforeTheActivationBoundary()
    {
        await ConfigureTenantAsync(enabled: true, DateTimeOffset.UtcNow.AddDays(1));
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);

        await ProcessPaymentAsync(paymentId);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task NotFallBackToProjectProfileWhenTenantExplicitlyDisabled()
    {
        await ConfigureTenantAsync(enabled: false, ActivationBoundaryUtc);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);

        await ProcessPaymentAsync(paymentId);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeferWithoutConfigurationAndRecoverOnceConfigured()
    {
        await RemoveTenantSettingsAsync();
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);

        await ProcessPaymentAsync(paymentId);
        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();

        await ConfigureTenantAsync(enabled: true, ActivationBoundaryUtc);
        await ProcessPaymentAsync(paymentId);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Paid);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task NotRewriteIssuedDocumentsAfterIssuerConfigurationChanges()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        await ProcessPaymentAsync(paymentId);

        await ConfigureTenantAsync(enabled: true, ActivationBoundaryUtc, "Renamed Issuer Ltd");
        await ProcessPaymentAsync(paymentId);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem().Issuer!.Name.ShouldBe(TenantIssuerName);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem().Issuer.Name.ShouldBe(TenantIssuerName);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
    }

    [Fact]
    public async Task SettleLaterInvoiceWithoutReissuingAnEarlierReceipt()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        (await IssueReceiptAsync(paymentId, issuerName: "Earlier Issuer")).ShouldNotBeNull();

        await ProcessPaymentAsync(paymentId);
        await ProcessPaymentAsync(paymentId);

        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(paymentId);
        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        receipt.Issuer.Name.ShouldBe("Earlier Issuer");
        receipt.RelatedInvoiceId.ShouldBeNull();
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
    }

    [Fact]
    public async Task ConvergeOnOneDocumentSetUnderConcurrentProcessing()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            try
            {
                await ProcessPaymentAsync(paymentId);
                return true;
            }
            catch (Exception)
            {
                // A losing worker may fail; outbox redelivery retries it.
                return false;
            }
        }));
        results.ShouldContain(true);
        await ProcessPaymentAsync(paymentId);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Paid);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
    }

    [Fact]
    public async Task IssueNothingForAnotherTenantsPayment()
    {
        var (_, paymentId) = await CreatePurchaseAsync(ForeignTenantId, ForeignAccountId, ForeignStakeholderId);

        await ProcessPaymentAsync(paymentId);

        (await QueryAsync(db => db.Invoices.IgnoreQueryFilters().CountAsync(item => item.TenantId == ForeignTenantId))).ShouldBe(0);
        (await CountReceiptsAsync(paymentId)).ShouldBe(0);
    }
}
