using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminInvoices;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminReceipts;
using BackendProjectTemplate.Application.FinancialDocuments.Sources;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments.Reading;

[Collection(nameof(ContainersCollection))]
public sealed class When_ReadingAdminFinancialDocuments_Should(ContainersFixture fixture)
    : FinancialDocumentReadIntegrationTestBase(fixture)
{
    [Theory]
    [InlineData(ApplicationRoles.Administrator)]
    [InlineData(ApplicationRoles.FinanceOfficer)]
    [InlineData(ApplicationRoles.SupportAgent)]
    public async Task AllowRolesHoldingTheReadPermission(string role)
    {
        var client = await SignInAsAdminAsync(role);

        (await client.GetAsync(EndpointUrl.AdminInvoices.V1)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync(EndpointUrl.AdminReceipts.V1)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ForbidCallersWithoutTheReadPermission()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var customer = await SignInAsync(StakeholderId);
        var compliance = await SignInAsAdminAsync(ApplicationRoles.ComplianceOfficer);

        foreach (var client in new[] { customer, compliance })
        {
            (await client.GetAsync(EndpointUrl.AdminInvoices.V1)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await client.GetAsync(EndpointUrl.AdminInvoices.DetailV1(purchase.InvoiceId))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await client.GetAsync(EndpointUrl.AdminReceipts.V1)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await client.GetAsync(EndpointUrl.AdminReceipts.DetailV1(purchase.ReceiptId))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task SearchAndFilterInvoicesAcrossCustomers()
    {
        var own = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var other = await CreatePaidPurchaseAsync(OtherStakeholderAccountId, OtherStakeholderId);
        var tenant = await CreatePaidPurchaseAsync(TenantAccountId, StakeholderId);
        var renewal = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(renewal.RenewalId);
        var renewalInvoiceId = (await InvoicesForRenewalAsync(renewal.RenewalId)).ShouldHaveSingleItem().Id;
        await SetDueDateAsync(renewalInvoiceId, DateTimeOffset.UtcNow.AddMinutes(-1));
        var (unissuedPurchaseId, _) = await CreatePurchaseAsync(TenantId, OtherStakeholderAccountId, OtherStakeholderId);
        var draftId = await CreateDraftAsync(
            new InvoiceSourceRequest(
                TenantId, OtherStakeholderAccountId, NairaId, FinancialDocumentSourceType.SubscriptionPurchase, unissuedPurchaseId, null),
            PlanPriceMajorUnits);
        var admin = await SignInAsAdminAsync(ApplicationRoles.FinanceOfficer);
        var scope = $"{EndpointUrl.AdminInvoices.V1}?tenantId={TenantId}";

        async Task<IReadOnlyList<Guid>> IdsAsync(string query) =>
            (await GetOkAsync<ListAdminInvoicesResponse>(admin, $"{scope}&{query}")).Items.Select(item => item.Id).ToArray();

        var all = await GetOkAsync<ListAdminInvoicesResponse>(admin, scope);
        all.TotalCount.ShouldBe(4);
        all.Items.Select(item => item.Id).ShouldNotContain(draftId);
        (await IdsAsync("status=Draft")).ShouldBe([draftId]);
        (await IdsAsync($"number={own.InvoiceNumber.ToLowerInvariant()}")).ShouldBe([own.InvoiceId]);
        (await IdsAsync($"billingAccountId={OtherStakeholderAccountId}")).ShouldBe([other.InvoiceId]);
        (await IdsAsync($"stakeholderId={OtherStakeholderId}")).ShouldBe([other.InvoiceId]);
        (await IdsAsync("customer=OTHER")).ShouldBe([other.InvoiceId]);
        (await IdsAsync("status=Overdue")).ShouldBe([renewalInvoiceId]);
        (await IdsAsync("overdue=true")).ShouldBe([renewalInvoiceId]);
        (await IdsAsync("overdue=false")).Count.ShouldBe(3);
        (await IdsAsync("sourceType=SubscriptionRenewal")).ShouldBe([renewalInvoiceId]);
        (await IdsAsync("currencyCode=ngn")).Count.ShouldBe(4);
        (await IdsAsync("currencyCode=USD")).ShouldBeEmpty();
        (await IdsAsync($"issuedFromUtc={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"))}")).ShouldBeEmpty();
        (await IdsAsync($"dueToUtc={Uri.EscapeDataString(DateTimeOffset.UtcNow.ToString("O"))}&status=Overdue")).ShouldBe([renewalInvoiceId]);
        (await IdsAsync($"paidFromUtc={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("O"))}&billingAccountId={TenantAccountId}&status=Paid"))
            .ShouldBe([tenant.InvoiceId]);
        (await GetOkAsync<ListAdminInvoicesResponse>(admin, $"{EndpointUrl.AdminInvoices.V1}?tenantId={ForeignTenantId}"))
            .Items.ShouldNotContain(item => item.TenantId == TenantId);

        var renewalDetail = await GetOkAsync<AdminInvoiceDetailResponse>(admin, EndpointUrl.AdminInvoices.DetailV1(renewalInvoiceId));
        renewalDetail.DisplayStatus.ShouldBe("Overdue");
        renewalDetail.BillingAccountDisplayName.ShouldBe("Customer");
        renewalDetail.Payment.IsPayable.ShouldBeFalse();
        var draft = await GetOkAsync<AdminInvoiceDetailResponse>(admin, EndpointUrl.AdminInvoices.DetailV1(draftId));
        draft.Number.ShouldBeNull();
        draft.DisplayStatus.ShouldBe("Draft");
        draft.Payment.Availability.ShouldBe("NotIssued");
    }

    [Fact]
    public async Task PageDeterministicallyWithAccurateTotals()
    {
        var purchases = new List<PaidPurchase>();
        foreach (var (account, stakeholder) in new[]
                 {
                     (StakeholderAccountId, StakeholderId),
                     (OtherStakeholderAccountId, OtherStakeholderId),
                     (TenantAccountId, StakeholderId)
                 })
        {
            purchases.Add(await CreatePaidPurchaseAsync(account, stakeholder));
        }

        var admin = await SignInAsAdminAsync(ApplicationRoles.Administrator);
        var url = $"{EndpointUrl.AdminInvoices.V1}?tenantId={TenantId}&sortBy=Number&sortDirection=Ascending&pageSize=2";

        var first = await GetOkAsync<ListAdminInvoicesResponse>(admin, $"{url}&page=1");
        var second = await GetOkAsync<ListAdminInvoicesResponse>(admin, $"{url}&page=2");
        var beyond = await GetOkAsync<ListAdminInvoicesResponse>(admin, $"{url}&page=3");

        first.TotalCount.ShouldBe(3);
        second.TotalCount.ShouldBe(3);
        first.Items.Count.ShouldBe(2);
        second.Items.Count.ShouldBe(1);
        beyond.Items.ShouldBeEmpty();
        first.Items.Concat(second.Items).Select(item => item.Number)
            .ShouldBe(purchases.Select(purchase => purchase.InvoiceNumber).Order(StringComparer.Ordinal));

        var receipts = await GetOkAsync<ListAdminReceiptsResponse>(
            admin,
            $"{EndpointUrl.AdminReceipts.V1}?tenantId={TenantId}&sortBy=Amount&sortDirection=Descending&pageSize=2");
        receipts.TotalCount.ShouldBe(3);
        receipts.Items.Count.ShouldBe(2);
    }

    [Fact]
    public async Task SearchReceiptsAndExposeOnlyOperationalPaymentFields()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var walletPaymentId = await CreateWalletTopUpAsync(TenantId, OtherStakeholderId, 10_000m, DollarId);
        await UseSeededProviderAsync(walletPaymentId);
        await ProcessPaymentAsync(walletPaymentId);
        var walletReceipt = (await ReceiptsForPaymentAsync(walletPaymentId)).ShouldHaveSingleItem();
        var admin = await SignInAsAdminAsync(ApplicationRoles.SupportAgent);
        var scope = $"{EndpointUrl.AdminReceipts.V1}?tenantId={TenantId}";

        async Task<IReadOnlyList<Guid>> IdsAsync(string query) =>
            (await GetOkAsync<ListAdminReceiptsResponse>(admin, $"{scope}&{query}")).Items.Select(item => item.Id).ToArray();

        (await IdsAsync("currencyCode=USD")).ShouldBe([walletReceipt.Id]);
        (await IdsAsync("source=WalletTopUp")).ShouldBe([walletReceipt.Id]);
        (await IdsAsync("source=SubscriptionPurchase")).ShouldBe([purchase.ReceiptId]);
        (await IdsAsync($"number={purchase.ReceiptNumber}")).ShouldBe([purchase.ReceiptId]);
        (await IdsAsync($"stakeholderId={OtherStakeholderId}")).ShouldBe([walletReceipt.Id]);
        (await IdsAsync($"paidToUtc={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("O"))}")).ShouldBeEmpty();

        var detail = await GetOkAsync<AdminReceiptDetailResponse>(admin, EndpointUrl.AdminReceipts.DetailV1(purchase.ReceiptId));
        detail.Invoice!.Id.ShouldBe(purchase.InvoiceId);
        detail.Payment.PaymentTransactionId.ShouldBe(purchase.PaymentId);
        var json = await GetJsonAsync(admin, EndpointUrl.AdminReceipts.DetailV1(walletReceipt.Id));
        json.ShouldNotContain("rawPayload", Case.Insensitive);
        json.ShouldNotContain("providerResponse", Case.Insensitive);
        json.ShouldNotContain("authorizationCode", Case.Insensitive);
        json.ShouldNotContain("secret", Case.Insensitive);
        json.ShouldContain("\"invoice\":null");
    }

    [Fact]
    public async Task RejectInvalidQueriesAndHideMissingDocuments()
    {
        var admin = await SignInAsAdminAsync(ApplicationRoles.Administrator);

        foreach (var query in new[] { "pageSize=101", "page=0", "sortBy=Customer", "currencyCode=NAIRA", "status=Pending", "sourceType=PaymentTransaction" })
        {
            (await admin.GetAsync($"{EndpointUrl.AdminInvoices.V1}?{query}")).StatusCode.ShouldBe(HttpStatusCode.BadRequest, query);
        }

        (await admin.GetAsync($"{EndpointUrl.AdminReceipts.V1}?sortBy=DueAt")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await ShouldBeNotFoundAsync(admin, EndpointUrl.AdminInvoices.DetailV1(Guid.CreateVersion7()), FinancialDocumentErrorCodes.InvoiceNotFound);
        await ShouldBeNotFoundAsync(admin, EndpointUrl.AdminReceipts.DetailV1(Guid.CreateVersion7()), FinancialDocumentErrorCodes.ReceiptNotFound);
    }
}
