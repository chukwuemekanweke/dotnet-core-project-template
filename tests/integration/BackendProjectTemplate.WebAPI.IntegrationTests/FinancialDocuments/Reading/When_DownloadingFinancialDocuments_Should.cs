using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments.Reading;

[Collection(nameof(ContainersCollection))]
public sealed class When_DownloadingFinancialDocuments_Should(ContainersFixture fixture)
    : FinancialDocumentReadIntegrationTestBase(fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApplyDocumentAccessRulesToInvoiceAndReceiptDownloads(bool isReceipt)
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var tenantPurchase = await CreatePaidPurchaseAsync(TenantAccountId, StakeholderId);
        var owner = await SignInAsync(StakeholderId);
        var colleague = await SignInAsync(OtherStakeholderId);
        var foreign = await SignInAsync(ForeignStakeholderId, ForeignTenantId);
        var admin = await SignInAsAdminAsync(ApplicationRoles.FinanceOfficer);

        string CustomerPath(PaidPurchase item) => isReceipt
            ? $"{EndpointUrl.Receipts.DetailV1(item.ReceiptId)}/pdf"
            : $"{EndpointUrl.Invoices.DetailV1(item.InvoiceId)}/pdf";
        var adminPath = isReceipt
            ? $"{EndpointUrl.AdminReceipts.DetailV1(purchase.ReceiptId)}/pdf"
            : $"{EndpointUrl.AdminInvoices.DetailV1(purchase.InvoiceId)}/pdf";
        var code = isReceipt ? FinancialDocumentErrorCodes.ReceiptNotFound : FinancialDocumentErrorCodes.InvoiceNotFound;
        await ShouldBeNotFoundAsync(colleague, CustomerPath(purchase), code);
        await ShouldBeNotFoundAsync(foreign, CustomerPath(purchase), code);
        var missing = isReceipt ? purchase with { ReceiptId = Guid.NewGuid() } : purchase with { InvoiceId = Guid.NewGuid() };
        await ShouldBeNotFoundAsync(owner, CustomerPath(missing), code);
        foreach (var (client, path) in new[] { (owner, CustomerPath(purchase)), (colleague, CustomerPath(tenantPurchase)), (admin, adminPath) })
        {
            using var response = await client.GetAsync(path);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
            var prefix = isReceipt ? "receipt-" : "invoice-";
            response.Content.Headers.ContentDisposition!.FileName!.Trim('"').ShouldStartWith(prefix);
            response.Content.Headers.ContentDisposition.FileName.Trim('"').ShouldEndWith(".pdf");
        }
    }

    [Fact]
    public async Task HideDraftInvoiceDownloadsFromTheAccountOwner()
    {
        var (purchaseId, _) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var draft = await CreateSubscriptionDraftAsync(purchaseId);
        var owner = await SignInAsync(StakeholderId);
        await ShouldBeNotFoundAsync(owner, $"{EndpointUrl.Invoices.DetailV1(draft)}/pdf", FinancialDocumentErrorCodes.InvoiceNotFound);
    }

    [Fact]
    public async Task ForbidAnAdministratorWithoutFinancialDocumentReadPermission()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var caller = await SignInAsAdminAsync(ApplicationRoles.ComplianceOfficer);
        using var invoice = await caller.GetAsync($"{EndpointUrl.AdminInvoices.DetailV1(purchase.InvoiceId)}/pdf");
        using var receipt = await caller.GetAsync($"{EndpointUrl.AdminReceipts.DetailV1(purchase.ReceiptId)}/pdf");
        invoice.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        receipt.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
