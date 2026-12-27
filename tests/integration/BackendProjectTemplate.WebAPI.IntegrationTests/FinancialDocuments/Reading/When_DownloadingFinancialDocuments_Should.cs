using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments.Reading;

[Collection(nameof(ContainersCollection))]
public sealed class When_RequestingFinancialDocumentPdfExports_Should(ContainersFixture fixture)
    : FinancialDocumentReadIntegrationTestBase(fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApplyDocumentAccessRulesWithoutStreamingPdfBytesFromWebApi(bool isReceipt)
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var tenantPurchase = await CreatePaidPurchaseAsync(TenantAccountId, StakeholderId);
        var owner = await SignInAsync(StakeholderId);
        var colleague = await SignInAsync(OtherStakeholderId);
        var foreign = await SignInAsync(ForeignStakeholderId, ForeignTenantId);
        var admin = await SignInAsAdminAsync(ApplicationRoles.FinanceOfficer);
        UseDistinctRateLimitPartitions(owner, colleague, foreign, admin);

        string CustomerPath(PaidPurchase item) => isReceipt
            ? $"{EndpointUrl.Receipts.DetailV1(item.ReceiptId)}/export"
            : $"{EndpointUrl.Invoices.DetailV1(item.InvoiceId)}/export";
        var adminPath = isReceipt
            ? $"{EndpointUrl.AdminReceipts.DetailV1(purchase.ReceiptId)}/export"
            : $"{EndpointUrl.AdminInvoices.DetailV1(purchase.InvoiceId)}/export";
        var code = isReceipt ? FinancialDocumentErrorCodes.ReceiptNotFound : FinancialDocumentErrorCodes.InvoiceNotFound;
        await ShouldExportBeNotFoundAsync(colleague, CustomerPath(purchase), code);
        await ShouldExportBeNotFoundAsync(foreign, CustomerPath(purchase), code);
        var missing = isReceipt ? purchase with { ReceiptId = Guid.NewGuid() } : purchase with { InvoiceId = Guid.NewGuid() };
        await ShouldExportBeNotFoundAsync(owner, CustomerPath(missing), code);
        foreach (var (client, path) in new[] { (owner, CustomerPath(purchase)), (colleague, CustomerPath(tenantPurchase)), (admin, adminPath) })
        {
            using var response = await SendExportAsync(client, path);
            response.StatusCode.ShouldBe(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
            response.Headers.Location.ShouldNotBeNull();
            response.Headers.Location!.ToString().ShouldContain("/exports/");
            response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        }
    }

    [Fact]
    public async Task HideDraftInvoiceDownloadsFromTheAccountOwner()
    {
        var (purchaseId, _) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var draft = await CreateSubscriptionDraftAsync(purchaseId);
        var owner = await SignInAsync(StakeholderId);
        UseDistinctRateLimitPartitions(owner);
        await ShouldExportBeNotFoundAsync(
            owner,
            $"{EndpointUrl.Invoices.DetailV1(draft)}/export",
            FinancialDocumentErrorCodes.InvoiceNotFound);
    }

    [Fact]
    public async Task ForbidAnAdministratorWithoutFinancialDocumentReadPermission()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var caller = await SignInAsAdminAsync(ApplicationRoles.ComplianceOfficer);
        UseDistinctRateLimitPartitions(caller);
        using var invoice = await SendExportAsync(caller, $"{EndpointUrl.AdminInvoices.DetailV1(purchase.InvoiceId)}/export");
        using var receipt = await SendExportAsync(caller, $"{EndpointUrl.AdminReceipts.DetailV1(purchase.ReceiptId)}/export");
        invoice.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        receipt.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static Task<HttpResponseMessage> SendExportAsync(HttpClient client, string url) =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Post, url)
        {
            Headers = { { "Idempotency-Key", Guid.CreateVersion7().ToString() } }
        });

    private static async Task ShouldExportBeNotFoundAsync(HttpClient client, string url, string code)
    {
        using var response = await SendExportAsync(client, url);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).ShouldContain(code);
    }

    private static void UseDistinctRateLimitPartitions(params HttpClient[] clients)
    {
        for (var index = 0; index < clients.Length; index++)
        {
            clients[index].DefaultRequestHeaders.Add("X-Forwarded-For", $"198.51.100.{20 + index}");
        }
    }
}
