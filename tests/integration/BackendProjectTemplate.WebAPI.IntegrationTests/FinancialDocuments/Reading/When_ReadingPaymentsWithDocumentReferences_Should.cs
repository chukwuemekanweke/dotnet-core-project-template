using BackendProjectTemplate.Application.Payments.Features.GetStakeholderWalletTopUpTransactionDetail;
using BackendProjectTemplate.Application.Subscriptions.Features.GetBillingHistory;
using BackendProjectTemplate.Application.Subscriptions.Features.GetSubscriptionPurchaseStatus;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments.Reading;

[Collection(nameof(ContainersCollection))]
public sealed class When_ReadingPaymentsWithDocumentReferences_Should(ContainersFixture fixture)
    : FinancialDocumentReadIntegrationTestBase(fixture)
{
    private string BillingHistoryUrl => $"{EndpointUrl.Subscriptions.BillingHistoryV1}?BillingAccountOwnerType=Stakeholder&Page=1&PageSize=20";

    [Fact]
    public async Task ReferenceThePurchaseDocumentsOnlyOnceIssued()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        await UseSeededProviderAsync(paymentId);
        var client = await SignInAsync(StakeholderId);
        var statusUrl = $"{EndpointUrl.Subscriptions.PurchaseStatusV1(purchaseId)}?BillingAccountOwnerType=Stakeholder";

        // A successful payment whose documents have not been issued yet carries no references.
        var before = await GetOkAsync<GetSubscriptionPurchaseStatusResponse>(client, statusUrl);
        before.InvoiceId.ShouldBeNull();
        before.InvoiceNumber.ShouldBeNull();
        before.ReceiptId.ShouldBeNull();
        before.ReceiptNumber.ShouldBeNull();
        var historyBefore = (await GetOkAsync<GetBillingHistoryResponse>(client, BillingHistoryUrl)).Items.ShouldHaveSingleItem();
        historyBefore.InvoiceId.ShouldBeNull();
        historyBefore.ReceiptId.ShouldBeNull();

        await ProcessPaymentAsync(paymentId);
        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();

        var after = await GetOkAsync<GetSubscriptionPurchaseStatusResponse>(client, statusUrl);
        after.InvoiceId.ShouldBe(invoice.Id);
        after.InvoiceNumber.ShouldBe(invoice.PublicNumber);
        after.ReceiptId.ShouldBe(receipt.Id);
        after.ReceiptNumber.ShouldBe(receipt.PublicNumber);
        var historyAfter = (await GetOkAsync<GetBillingHistoryResponse>(client, BillingHistoryUrl)).Items.ShouldHaveSingleItem();
        historyAfter.PaymentTransactionId.ShouldBe(paymentId);
        historyAfter.InvoiceId.ShouldBe(invoice.Id);
        historyAfter.InvoiceNumber.ShouldBe(invoice.PublicNumber);
        historyAfter.ReceiptId.ShouldBe(receipt.Id);
        historyAfter.ReceiptNumber.ShouldBe(receipt.PublicNumber);
    }

    [Fact]
    public async Task ReferenceTheRenewalInvoiceFromEveryAttemptButTheReceiptOnlyFromThePayingOne()
    {
        var renewal = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(renewal.RenewalId);
        var failedPaymentId = await AddRenewalAttemptAsync(renewal, AttemptOutcome.Failed);
        var paymentId = await AddRenewalAttemptAsync(renewal, AttemptOutcome.Succeeded);
        await UseSeededProviderAsync(failedPaymentId);
        await UseSeededProviderAsync(paymentId);
        await ProcessPaymentAsync(paymentId);
        var invoice = (await InvoicesForRenewalAsync(renewal.RenewalId)).ShouldHaveSingleItem();
        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        var client = await SignInAsync(StakeholderId);

        var items = (await GetOkAsync<GetBillingHistoryResponse>(client, BillingHistoryUrl)).Items;

        var paid = items.Single(item => item.PaymentTransactionId == paymentId);
        paid.InvoiceId.ShouldBe(invoice.Id);
        paid.ReceiptId.ShouldBe(receipt.Id);
        var failed = items.Single(item => item.PaymentTransactionId == failedPaymentId);
        failed.InvoiceId.ShouldBe(invoice.Id);
        failed.ReceiptId.ShouldBeNull();
        failed.ReceiptNumber.ShouldBeNull();
    }

    [Fact]
    public async Task ReferenceOnlyTheReceiptOfAWalletTopUp()
    {
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);
        await UseSeededProviderAsync(paymentId);
        var walletTransactionId = await WalletTransactionIdAsync(paymentId);
        var client = await SignInAsync(StakeholderId);
        var url = EndpointUrl.Payments.WalletTopUpTransactionDetailsV1(walletTransactionId);

        var before = await GetOkAsync<GetStakeholderWalletTopUpTransactionDetailResponse>(client, url);
        before.ReceiptId.ShouldBeNull();
        before.ReceiptNumber.ShouldBeNull();

        await ProcessPaymentAsync(paymentId);
        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();

        var after = await GetOkAsync<GetStakeholderWalletTopUpTransactionDetailResponse>(client, url);
        after.ReceiptId.ShouldBe(receipt.Id);
        after.ReceiptNumber.ShouldBe(receipt.PublicNumber);
        (await GetJsonAsync(client, url)).ShouldNotContain("invoice", Case.Insensitive);
    }

    [Fact]
    public async Task NeverReferenceAnotherCustomersDocuments()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var other = await SignInAsync(OtherStakeholderId);

        (await GetOkAsync<GetBillingHistoryResponse>(other, BillingHistoryUrl)).Items.ShouldBeEmpty();
        using var status = await other.GetAsync(
            $"{EndpointUrl.Subscriptions.PurchaseStatusV1(purchase.PurchaseId)}?BillingAccountOwnerType=Stakeholder");
        (await status.Content.ReadAsStringAsync()).ShouldNotContain(purchase.InvoiceNumber);
        status.IsSuccessStatusCode.ShouldBeFalse();
    }
}
