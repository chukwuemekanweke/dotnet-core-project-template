using BackendProjectTemplate.Application.FinancialDocuments.Features.GetInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListReceipts;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments.Reading;

[Collection(nameof(ContainersCollection))]
public sealed class When_ReadingCustomerFinancialDocuments_Should(ContainersFixture fixture)
    : FinancialDocumentReadIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnTheCustomersPersistedInvoiceAndReceipt()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var originalName = await QueryAsync(db => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .SingleAsync(db.SubscriptionPlans.Where(plan => plan.Id == PlanId).Select(plan => plan.Name)));
        await ExecuteSqlAsync($"""UPDATE payments."SubscriptionPlans" SET "Name" = 'Renamed plan' WHERE "Id" = {PlanId}""");
        var client = await SignInAsync(StakeholderId);

        var invoices = await GetOkAsync<ListInvoicesResponse>(client, EndpointUrl.Invoices.V1);
        var summary = invoices.Items.ShouldHaveSingleItem();
        invoices.NextCursor.ShouldBeNull();
        summary.Id.ShouldBe(purchase.InvoiceId);
        summary.Number.ShouldBe(purchase.InvoiceNumber);
        summary.Status.ShouldBe("Paid");
        summary.DisplayStatus.ShouldBe("Paid");
        summary.SourceType.ShouldBe("SubscriptionPurchase");
        summary.Total.ShouldBe(PlanPrice);
        summary.AmountPaid.ShouldBe(PlanPrice);
        summary.AmountDue.ShouldBe(0m);
        summary.Payment.IsPayable.ShouldBeFalse();
        summary.Payment.Availability.ShouldBe("Paid");
        summary.Receipt!.Id.ShouldBe(purchase.ReceiptId);
        summary.Receipt.Number.ShouldBe(purchase.ReceiptNumber);
        summary.Subscription!.SubscriptionPurchaseId.ShouldBe(purchase.PurchaseId);
        summary.Subscription.PlanName.ShouldBe(originalName);

        var invoice = await GetOkAsync<InvoiceDetailResponse>(client, EndpointUrl.Invoices.DetailV1(purchase.InvoiceId));
        invoice.Issuer!.Name.ShouldBe(TenantIssuerName);
        invoice.Lines.ShouldHaveSingleItem().Total.ShouldBe(PlanPrice);
        invoice.TaxBreakdown.ShouldHaveSingleItem().TaxAmount.ShouldBe(0m);
        invoice.Settlement.ShouldNotBeNull();
        invoice.Settlement.ProviderName.ShouldNotBeNullOrWhiteSpace();
        var invoiceJson = await GetJsonAsync(client, EndpointUrl.Invoices.DetailV1(purchase.InvoiceId));
        invoiceJson.ShouldNotContain("providerReference", Case.Insensitive);
        invoiceJson.ShouldNotContain($"provider-{purchase.PaymentId:N}");
        // Amounts are actual currency values; no representation metadata is ever exposed alongside them.
        var receiptJson = await GetJsonAsync(client, EndpointUrl.Receipts.DetailV1(purchase.ReceiptId));
        foreach (var json in new[] { invoiceJson, receiptJson, await GetJsonAsync(client, EndpointUrl.Invoices.V1), await GetJsonAsync(client, EndpointUrl.Receipts.V1) })
        {
            json.ShouldNotContain("amountUnit", Case.Insensitive);
            json.ShouldNotContain("minorUnit", Case.Insensitive);
            json.ShouldNotContain("currencyDecimalPlaces", Case.Insensitive);
        }

        var receipts = await GetOkAsync<ListReceiptsResponse>(client, EndpointUrl.Receipts.V1);
        var receiptSummary = receipts.Items.ShouldHaveSingleItem();
        receiptSummary.Source.ShouldBe("SubscriptionPurchase");
        receiptSummary.Invoice!.Id.ShouldBe(purchase.InvoiceId);
        receiptSummary.AmountReceived.ShouldBe(PlanPrice);
        receiptSummary.Subscription!.PlanName.ShouldBe(originalName);
        var receipt = await GetOkAsync<ReceiptDetailResponse>(client, EndpointUrl.Receipts.DetailV1(purchase.ReceiptId));
        receipt.Number.ShouldBe(purchase.ReceiptNumber);
        receipt.InvoiceBreakdown!.Total.ShouldBe(PlanPrice);
        receipt.InvoiceBreakdown.Lines.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task HideAnotherCustomersDocumentsLikeMissingOnes()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var other = await SignInAsync(OtherStakeholderId);

        (await GetOkAsync<ListInvoicesResponse>(other, EndpointUrl.Invoices.V1)).Items.ShouldBeEmpty();
        (await GetOkAsync<ListReceiptsResponse>(other, EndpointUrl.Receipts.V1)).Items.ShouldBeEmpty();
        await ShouldBeNotFoundAsync(other, EndpointUrl.Invoices.DetailV1(purchase.InvoiceId), FinancialDocumentErrorCodes.InvoiceNotFound);
        await ShouldBeNotFoundAsync(other, EndpointUrl.Receipts.DetailV1(purchase.ReceiptId), FinancialDocumentErrorCodes.ReceiptNotFound);
        await ShouldBeNotFoundAsync(other, EndpointUrl.Invoices.DetailV1(Guid.CreateVersion7()), FinancialDocumentErrorCodes.InvoiceNotFound);
    }

    [Fact]
    public async Task ShareTenantOwnedDocumentsWithinTheTenantOnly()
    {
        var purchase = await CreatePaidPurchaseAsync(TenantAccountId, StakeholderId);
        var colleague = await SignInAsync(OtherStakeholderId);

        var all = await GetOkAsync<ListInvoicesResponse>(colleague, EndpointUrl.Invoices.V1);
        all.Items.ShouldHaveSingleItem().BillingAccountOwnerType.ShouldBe("Tenant");
        (await GetOkAsync<ListInvoicesResponse>(colleague, $"{EndpointUrl.Invoices.V1}?billingAccountOwnerType=Stakeholder"))
            .Items.ShouldBeEmpty();
        (await GetOkAsync<InvoiceDetailResponse>(colleague, EndpointUrl.Invoices.DetailV1(purchase.InvoiceId)))
            .Id.ShouldBe(purchase.InvoiceId);

        // A stakeholder of another tenant cannot select this tenant with the client-supplied header.
        var foreign = await SignInAsync(ForeignStakeholderId, ForeignTenantId);
        foreign.DefaultRequestHeaders.Remove("X-Tenant-Id");
        foreign.DefaultRequestHeaders.Add("X-Tenant-Id", TenantId.ToString());
        (await foreign.GetAsync(EndpointUrl.Invoices.V1)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await foreign.GetAsync(EndpointUrl.Receipts.V1)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await foreign.GetAsync(EndpointUrl.Invoices.DetailV1(purchase.InvoiceId))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await foreign.GetAsync(EndpointUrl.Receipts.DetailV1(purchase.ReceiptId))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task NeverExposeDrafts()
    {
        var renewal = await CreateRenewalAsync();
        var draftId = await CreateRenewalDraftAsync(renewal.RenewalId);
        var client = await SignInAsync(StakeholderId);

        (await GetOkAsync<ListInvoicesResponse>(client, EndpointUrl.Invoices.V1)).Items.ShouldNotContain(item => item.Id == draftId);
        await ShouldBeNotFoundAsync(client, EndpointUrl.Invoices.DetailV1(draftId), FinancialDocumentErrorCodes.InvoiceNotFound);
        using var draftFilter = await client.GetAsync($"{EndpointUrl.Invoices.V1}?status=Draft");
        draftFilter.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReturnWalletTopUpReceiptsWithoutAnInvoice()
    {
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);
        await UseSeededProviderAsync(paymentId);
        await ProcessPaymentAsync(paymentId);
        var receiptId = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem().Id;
        var client = await SignInAsync(StakeholderId);

        var receipts = await GetOkAsync<ListReceiptsResponse>(client, $"{EndpointUrl.Receipts.V1}?source=WalletTopUp");
        var summary = receipts.Items.ShouldHaveSingleItem();
        summary.Id.ShouldBe(receiptId);
        summary.Invoice.ShouldBeNull();
        summary.Subscription.ShouldBeNull();
        summary.WalletTransactionId.ShouldBe(await WalletTransactionIdAsync(paymentId));
        summary.AmountReceived.ShouldBe(50m);
        var detail = await GetOkAsync<ReceiptDetailResponse>(client, EndpointUrl.Receipts.DetailV1(receiptId));
        detail.Invoice.ShouldBeNull();
        detail.InvoiceBreakdown.ShouldBeNull();
        (await GetOkAsync<ListReceiptsResponse>(client, $"{EndpointUrl.Receipts.V1}?source=SubscriptionPurchase")).Items.ShouldBeEmpty();
        (await GetOkAsync<ListInvoicesResponse>(client, EndpointUrl.Invoices.V1)).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task RejectAnonymousReads()
    {
        using var anonymous = CreateRawClient();
        anonymous.DefaultRequestHeaders.Add("X-Tenant-Id", TenantId.ToString());

        (await anonymous.GetAsync(EndpointUrl.Invoices.V1)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await anonymous.GetAsync(EndpointUrl.Receipts.V1)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
