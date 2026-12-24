using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoiceStatistics;
using BackendProjectTemplate.Application.FinancialDocuments.Sources;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments.Reading;

[Collection(nameof(ContainersCollection))]
public sealed class When_ReadingInvoiceStatistics_Should(ContainersFixture fixture)
    : FinancialDocumentReadIntegrationTestBase(fixture)
{
    [Fact]
    public async Task SummarizeCollectedAndOverdueAmountsForTheSelectedTenantAndCurrency()
    {
        await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        const decimal dollarPrice = 37.25m;
        var dollarPlan = SubscriptionPlan.Create($"USD-{Guid.NewGuid():N}", "Dollar plan", dollarPrice, DollarId, BillingInterval.Monthly, true);
        var (_, dollarPaymentId) = await CreatePurchaseAsync(TenantId, TenantAccountId, StakeholderId, additionalPlan: dollarPlan);
        await UseSeededProviderAsync(dollarPaymentId);
        await ProcessPaymentAsync(dollarPaymentId);
        var (draftPurchaseId, _) = await CreatePurchaseAsync(TenantId, OtherStakeholderAccountId, OtherStakeholderId);
        await CreateDraftAsync(new InvoiceSourceRequest(
            TenantId, OtherStakeholderAccountId, NairaId, FinancialDocumentSourceType.SubscriptionPurchase, draftPurchaseId, null), PlanPrice);
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        var invoice = (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
        await SetDueDateAsync(invoice.Id, DateTimeOffset.UtcNow.AddMinutes(-1));
        var url = $"{EndpointUrl.AdminInvoices.V1}/summary";
        var customer = await SignInAsync(StakeholderId);
        using var forbidden = await customer.GetAsync(url);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var admin = await SignInAsAdminAsync(ApplicationRoles.FinanceOfficer);
        var query = $"{url}?tenantId={TenantId}";
        var totals = (await GetOkAsync<AdminInvoiceStatisticsResponse[]>(admin, $"{query}&currencyCode=NGN")).ShouldHaveSingleItem();
        totals.InvoiceCount.ShouldBe(2);
        totals.Collected.ShouldBe(PlanPrice);
        totals.Outstanding.ShouldBe(setup.Price);
        totals.Overdue.ShouldBe(setup.Price);
        totals.Invoiced.ShouldBe(PlanPrice + setup.Price);

        var byCurrency = await GetOkAsync<AdminInvoiceStatisticsResponse[]>(admin, query);
        byCurrency.Length.ShouldBe(2);
        byCurrency.Single(group => group.CurrencyCode == "NGN").ShouldBe(totals);
        var dollars = byCurrency.Single(group => group.CurrencyCode == "USD");
        dollars.Invoiced.ShouldBe(dollarPrice);
        dollars.Collected.ShouldBe(dollarPrice);
        dollars.Outstanding.ShouldBe(0m);
        (await GetOkAsync<AdminInvoiceStatisticsResponse[]>(admin, $"{query}&currencyCode=EUR")).ShouldBeEmpty();
        (await GetOkAsync<AdminInvoiceStatisticsResponse[]>(admin, $"{url}?tenantId={ForeignTenantId}")).ShouldBeEmpty();
        var boundary = Uri.EscapeDataString(invoice.IssuedAtUtc!.Value.ToString("O"));
        var from = (await GetOkAsync<AdminInvoiceStatisticsResponse[]>(admin, $"{query}&currencyCode=NGN&issuedFromUtc={boundary}")).ShouldHaveSingleItem();
        from.Outstanding.ShouldBe(setup.Price);
        var equivalentOffsetBoundary = Uri.EscapeDataString(invoice.IssuedAtUtc.Value.ToOffset(TimeSpan.FromHours(5.5)).ToString("O"));
        var fromEquivalentOffset = (await GetOkAsync<AdminInvoiceStatisticsResponse[]>(
            admin,
            $"{query}&currencyCode=NGN&issuedFromUtc={equivalentOffsetBoundary}")).ShouldHaveSingleItem();
        fromEquivalentOffset.ShouldBe(from);
        var before = (await GetOkAsync<AdminInvoiceStatisticsResponse[]>(admin, $"{query}&currencyCode=NGN&issuedToUtc={boundary}")).ShouldHaveSingleItem();
        before.Outstanding.ShouldBe(0m);

        await SetDueDateAsync(invoice.Id, invoice.DueAtUtc!.Value);
        await MarkRenewalAsync(setup.RenewalId, renewal => renewal.MarkExhausted(DateTimeOffset.UtcNow));
        await VoidRenewalInvoiceAsync(setup.RenewalId);
        var afterVoid = (await GetOkAsync<AdminInvoiceStatisticsResponse[]>(admin, $"{query}&currencyCode=NGN")).ShouldHaveSingleItem();
        afterVoid.InvoiceCount.ShouldBe(1);
        afterVoid.Invoiced.ShouldBe(PlanPrice);
        afterVoid.Overdue.ShouldBe(0m);
    }
}
