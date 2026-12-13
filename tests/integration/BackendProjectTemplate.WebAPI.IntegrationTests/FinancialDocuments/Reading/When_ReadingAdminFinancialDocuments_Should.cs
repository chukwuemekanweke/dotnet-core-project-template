using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminInvoices;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminReceipts;
using BackendProjectTemplate.Application.FinancialDocuments.Sources;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments;
using Microsoft.Extensions.DependencyInjection;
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
            PlanPrice);
        var admin = await SignInAsAdminAsync(ApplicationRoles.FinanceOfficer);
        var scope = $"{EndpointUrl.AdminInvoices.V1}?tenantId={TenantId}";

        async Task<IReadOnlyList<Guid>> IdsAsync(string query) =>
            (await GetOkAsync<ListAdminInvoicesResponse>(admin, $"{scope}&{query}")).Items.Select(item => item.Id).ToArray();

        var all = await GetOkAsync<ListAdminInvoicesResponse>(admin, scope);
        all.Items.Count.ShouldBe(4);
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
    public async Task WalkEveryInvoiceSortWithCursorsWithoutSkippingOrRepeating()
    {
        // Three paid purchases share one price (Total ties), and an unpaid renewal invoice has no PaidAt (null keys).
        foreach (var (account, stakeholder) in new[]
                 {
                     (StakeholderAccountId, StakeholderId),
                     (OtherStakeholderAccountId, OtherStakeholderId),
                     (TenantAccountId, StakeholderId)
                 })
        {
            await CreatePaidPurchaseAsync(account, stakeholder);
        }

        var renewal = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(renewal.RenewalId);
        foreach (var (account, stakeholder) in new[] { (StakeholderAccountId, StakeholderId), (OtherStakeholderAccountId, OtherStakeholderId) })
        {
            var (purchaseId, _) = await CreatePurchaseAsync(TenantId, account, stakeholder);
            await CreateDraftAsync(
                new InvoiceSourceRequest(TenantId, account, NairaId, FinancialDocumentSourceType.SubscriptionPurchase, purchaseId, null),
                PlanPrice);
        }

        // Walked through the handler: one HTTP request per page would trip the API rate limiter.
        foreach (var status in new InvoiceDisplayStatus?[] { null, InvoiceDisplayStatus.Draft })
        {
            foreach (var sortBy in Enum.GetValues<InvoiceSortField>())
            {
                foreach (var direction in Enum.GetValues<FinancialDocumentSortDirection>())
                {
                    var expected = await ListInvoicesAsync(status, sortBy, direction, null, 100);
                    expected.NextCursor.ShouldBeNull();
                    expected.Items.Count.ShouldBe(status is null ? 4 : 2);

                    var walked = new List<Guid>();
                    string? cursor = null;
                    do
                    {
                        var page = await ListInvoicesAsync(status, sortBy, direction, cursor, 1);
                        walked.AddRange(page.Items.Select(item => item.Id));
                        cursor = page.NextCursor;
                        walked.Count.ShouldBeLessThanOrEqualTo(expected.Items.Count, $"{sortBy} {direction} {status}");
                    }
                    while (cursor is not null);

                    walked.ShouldBe(expected.Items.Select(item => item.Id), $"{sortBy} {direction} {status}");
                }
            }
        }

        var byNumber = await ListInvoicesAsync(null, InvoiceSortField.Number, FinancialDocumentSortDirection.Ascending, null, 100);
        byNumber.Items.Select(item => item.Number).ShouldBe(byNumber.Items.Select(item => item.Number).Order(StringComparer.Ordinal));
        var byPaidAt = await ListInvoicesAsync(null, InvoiceSortField.PaidAt, FinancialDocumentSortDirection.Ascending, null, 100);
        byPaidAt.Items[^1].PaidAtUtc.ShouldBeNull();
        var byPaidAtDescending = await ListInvoicesAsync(null, InvoiceSortField.PaidAt, FinancialDocumentSortDirection.Descending, null, 100);
        byPaidAtDescending.Items[0].PaidAtUtc.ShouldBeNull();
    }

    [Fact]
    public async Task WalkEveryReceiptSortWithCursorsAndRejectCursorsFromAnotherSort()
    {
        foreach (var (account, stakeholder) in new[]
                 {
                     (StakeholderAccountId, StakeholderId),
                     (OtherStakeholderAccountId, OtherStakeholderId),
                     (TenantAccountId, StakeholderId)
                 })
        {
            await CreatePaidPurchaseAsync(account, stakeholder);
        }

        var walletPaymentId = await CreateWalletTopUpAsync(TenantId, OtherStakeholderId, 100.00m, DollarId);
        await UseSeededProviderAsync(walletPaymentId);
        await ProcessPaymentAsync(walletPaymentId);

        foreach (var sortBy in Enum.GetValues<ReceiptSortField>())
        {
            foreach (var direction in Enum.GetValues<FinancialDocumentSortDirection>())
            {
                var expected = await ListReceiptsAsync(sortBy, direction, null, 100);
                expected.Items.Count.ShouldBe(4);

                var walked = new List<Guid>();
                string? cursor = null;
                do
                {
                    var page = await ListReceiptsAsync(sortBy, direction, cursor, 1);
                    walked.AddRange(page.Items.Select(item => item.Id));
                    cursor = page.NextCursor;
                    walked.Count.ShouldBeLessThanOrEqualTo(expected.Items.Count, $"{sortBy} {direction}");
                }
                while (cursor is not null);

                walked.ShouldBe(expected.Items.Select(item => item.Id), $"{sortBy} {direction}");
            }
        }

        var admin = await SignInAsAdminAsync(ApplicationRoles.Administrator);

        var amountCursor = (await GetOkAsync<ListAdminReceiptsResponse>(
            admin, $"{EndpointUrl.AdminReceipts.V1}?tenantId={TenantId}&sortBy=Amount&limit=1")).NextCursor.ShouldNotBeNull();
        var replayed = await admin.GetAsync(
            $"{EndpointUrl.AdminReceipts.V1}?tenantId={TenantId}&sortBy=PaidAt&cursor={Uri.EscapeDataString(amountCursor)}");
        replayed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var json = await GetJsonAsync(admin, $"{EndpointUrl.AdminReceipts.V1}?tenantId={TenantId}&limit=1");
        json.ShouldContain("\"nextCursor\"");
        json.ShouldNotContain("\"totalCount\"");
        json.ShouldNotContain("\"page\"");
    }

    [Fact]
    public async Task SearchReceiptsAndExposeOnlyOperationalPaymentFields()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var walletPaymentId = await CreateWalletTopUpAsync(TenantId, OtherStakeholderId, 100.00m, DollarId);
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

        foreach (var query in new[] { "limit=101", "limit=0", "cursor=not-a-cursor", "sortBy=Customer", "currencyCode=NAIRA", "status=Pending", "sourceType=PaymentTransaction" })
        {
            (await admin.GetAsync($"{EndpointUrl.AdminInvoices.V1}?{query}")).StatusCode.ShouldBe(HttpStatusCode.BadRequest, query);
        }

        (await admin.GetAsync($"{EndpointUrl.AdminReceipts.V1}?sortBy=DueAt")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await ShouldBeNotFoundAsync(admin, EndpointUrl.AdminInvoices.DetailV1(Guid.CreateVersion7()), FinancialDocumentErrorCodes.InvoiceNotFound);
        await ShouldBeNotFoundAsync(admin, EndpointUrl.AdminReceipts.DetailV1(Guid.CreateVersion7()), FinancialDocumentErrorCodes.ReceiptNotFound);
    }

    private async Task<ListAdminInvoicesResponse> ListInvoicesAsync(
        InvoiceDisplayStatus? status,
        InvoiceSortField sortBy,
        FinancialDocumentSortDirection direction,
        string? cursor,
        int limit)
    {
        using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ListAdminInvoicesHandler>().HandleAsync(
            new ListAdminInvoicesCommand(
                status, null, null, TenantId, null, null, null, null, null, null, null, null, null, null, null,
                sortBy, direction, cursor, limit),
            CancellationToken.None);
    }

    private async Task<ListAdminReceiptsResponse> ListReceiptsAsync(
        ReceiptSortField sortBy,
        FinancialDocumentSortDirection direction,
        string? cursor,
        int limit)
    {
        using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ListAdminReceiptsHandler>().HandleAsync(
            new ListAdminReceiptsCommand(null, TenantId, null, null, null, null, null, null, null, null, null, sortBy, direction, cursor, limit),
            CancellationToken.None);
    }
}
