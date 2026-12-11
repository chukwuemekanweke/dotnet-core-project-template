using BackendProjectTemplate.Application.Authentication.Features.SignIn;
using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.WebAPI.Features.Authentication.Sessions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments.Reading;

/// <summary>
/// Reads financial documents through the HTTP API as real signed-in customers and administrators, over documents
/// produced by the real issuance workflow.
/// </summary>
public abstract class FinancialDocumentReadIntegrationTestBase(ContainersFixture fixture)
    : FinancialDocumentWorkflowIntegrationTestBase(fixture)
{
    private readonly List<HttpClient> _clients = [];

    public override async Task DisposeAsync()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }

        await base.DisposeAsync();
    }

    /// <summary>Signs a seeded stakeholder in to its own tenant, as the browser would.</summary>
    protected async Task<HttpClient> SignInAsync(Guid stakeholderId, Guid? tenantId = null)
    {
        var client = CreateRawClient();
        _clients.Add(client);
        client.DefaultRequestHeaders.Add("X-Tenant-Id", (tenantId ?? TenantId).ToString());
        using var response = await client.PostAsJsonAsync(
            EndpointUrl.Sessions.V1,
            new SignInRequest(EmailOf(stakeholderId), SeededPassword));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var payload = await response.Content.ReadFromJsonAsync<SignInResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", payload!.AccessToken);
        return client;
    }

    /// <summary>Signs the seeded administrator in, holding exactly the given roles.</summary>
    protected async Task<HttpClient> SignInAsAdminAsync(params string[] roles)
    {
        var client = await SignInAsync(AdminStakeholderId, ForeignTenantId);
        using var scope = CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await userManager.FindByIdAsync(AdminUserId.ToString());
        (await userManager.SetTwoFactorEnabledAsync(user!, true)).Succeeded.ShouldBeTrue();
        foreach (var role in roles)
        {
            (await userManager.AddToRoleAsync(user!, role)).Succeeded.ShouldBeTrue();
        }

        return client;
    }

    protected static async Task<T> GetOkAsync<T>(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    protected static async Task<string> GetJsonAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return body;
    }

    protected static async Task ShouldBeNotFoundAsync(HttpClient client, string url, string code)
    {
        using var response = await client.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).ShouldContain(code);
    }

    /// <summary>Purchases the plan and runs the real document workflow: a paid purchase invoice and its receipt.</summary>
    protected async Task<PaidPurchase> CreatePaidPurchaseAsync(
        Guid accountId,
        Guid stakeholderId,
        DateTimeOffset? expiresAtUtc = null)
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId,
            accountId,
            stakeholderId,
            completedAtUtc: expiresAtUtc?.AddMinutes(-5),
            expiresAtUtc: expiresAtUtc);
        await UseSeededProviderAsync(paymentId);
        await ProcessPaymentAsync(paymentId);
        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        return new PaidPurchase(purchaseId, paymentId, invoice.Id, invoice.PublicNumber!, receipt.Id, receipt.PublicNumber);
    }

    /// <summary>Points a payment at the seeded provider, which payment read models join to.</summary>
    protected Task UseSeededProviderAsync(Guid paymentId) =>
        ExecuteSqlAsync($"""UPDATE payments."PaymentTransactions" SET "PaymentProviderId" = {PaymentProviderId} WHERE "Id" = {paymentId}""");

    /// <summary>
    /// Moves an issued invoice's due date through the privileged maintenance path, standing in for the passage of time
    /// without any status mutation.
    /// </summary>
    protected Task SetDueDateAsync(Guid invoiceId, DateTimeOffset dueAtUtc) =>
        ExecuteAsync(async dbContext =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            await dbContext.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica");
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE financial_documents."Invoices" SET "DueAtUtc" = {dueAtUtc} WHERE "Id" = {invoiceId}""");
            await transaction.CommitAsync();
        });

    protected Task<Guid> WalletTransactionIdAsync(Guid paymentId) =>
        QueryAsync(dbContext => dbContext.WalletTransactions.IgnoreQueryFilters()
            .Where(item => item.PaymentTransactionId == paymentId)
            .Select(item => item.Id)
            .SingleAsync());

    protected sealed record PaidPurchase(
        Guid PurchaseId,
        Guid PaymentId,
        Guid InvoiceId,
        string InvoiceNumber,
        Guid ReceiptId,
        string ReceiptNumber);
}
