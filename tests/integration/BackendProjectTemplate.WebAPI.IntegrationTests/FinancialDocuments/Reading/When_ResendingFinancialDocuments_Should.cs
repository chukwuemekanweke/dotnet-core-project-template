using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using System.Net;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments.Reading;

[Collection(nameof(ContainersCollection))]
public sealed class When_RequestingFinancialDocumentExports_Should(ContainersFixture fixture)
    : FinancialDocumentReadIntegrationTestBase(fixture)
{
    [Fact]
    public async Task DeliverToTheVerifiedRequesterInsteadOfTheHistoricalRecipient()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        await ExecuteAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE financial_documents."Receipts" SET "RecipientEmail" = NULL WHERE "Id" = {purchase.ReceiptId}
                """);
            await transaction.CommitAsync();
        });
        var caller = await SignInAsync(StakeholderId);
        UseDistinctRateLimitPartition(caller, 40);
        var key = Guid.NewGuid();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{EndpointUrl.Receipts.DetailV1(purchase.ReceiptId)}/export")
        {
            Headers = { { "Idempotency-Key", key.ToString() } }
        };
        using var response = await caller.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        var export = await QueryAsync(db => db.Set<ExportRequest>().SingleAsync(item => item.IdempotencyKey == key));
        export.RecipientEmail.ShouldBe(EmailOf(StakeholderId));
    }

    [Fact]
    public async Task EnforceAuthenticationAndTenantScopeBeforeRequestingAnExport()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var url = $"{EndpointUrl.Invoices.DetailV1(purchase.InvoiceId)}/export";
        using var anonymous = CreateRawClient();
        anonymous.DefaultRequestHeaders.Add("X-Tenant-Id", TenantId.ToString());
        var foreign = await SignInAsync(ForeignStakeholderId, ForeignTenantId);
        var colleague = await SignInAsync(OtherStakeholderId);
        UseDistinctRateLimitPartition(anonymous, 41);
        UseDistinctRateLimitPartition(foreign, 42);
        UseDistinctRateLimitPartition(colleague, 43);

        foreach (var (client, status) in new[]
        {
            (anonymous, HttpStatusCode.Unauthorized),
            (foreign, HttpStatusCode.NotFound),
            (colleague, HttpStatusCode.NotFound)
        })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Headers = { { "Idempotency-Key", Guid.NewGuid().ToString() } }
            };
            using var response = await client.SendAsync(request);
            response.StatusCode.ShouldBe(status);
        }
    }

    [Fact]
    public async Task AcceptConcurrentAndRepeatedRequestsWithOneExportAndGenerationCommandPerKey()
    {
        var purchase = await CreatePaidPurchaseAsync(TenantAccountId, StakeholderId);
        var caller = await SignInAsync(OtherStakeholderId);
        UseDistinctRateLimitPartition(caller, 44);
        var url = $"{EndpointUrl.Invoices.DetailV1(purchase.InvoiceId)}/export";
        var key = Guid.NewGuid();

        Task<HttpResponseMessage> SendAsync(Guid requestKey) => caller.SendAsync(new HttpRequestMessage(HttpMethod.Post, url)
        {
            Headers = { { "Idempotency-Key", requestKey.ToString() } }
        });

        var responses = await Task.WhenAll(SendAsync(key), SendAsync(key));
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
            }
        }

        using var replay = await SendAsync(key);
        replay.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var export = await QueryAsync(db => db.Set<ExportRequest>()
            .SingleAsync(item => item.RequestedByStakeholderId == OtherStakeholderId && item.IdempotencyKey == key));
        export.RecipientEmail.ShouldBe(EmailOf(OtherStakeholderId));
        (await QueryAsync(db => db.OutboxMessages.CountAsync(message => message.Payload.Contains(export.Id.ToString()))))
            .ShouldBe(1);

        var secondKey = Guid.NewGuid();
        using var second = await SendAsync(secondKey);
        second.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await QueryAsync(db => db.Set<ExportRequest>().CountAsync(item =>
            item.RequestedByStakeholderId == OtherStakeholderId &&
            (item.IdempotencyKey == key || item.IdempotencyKey == secondKey))))
            .ShouldBe(2);

        using var lastAllowed = await SendAsync(key);
        lastAllowed.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        using var limited = await SendAsync(Guid.NewGuid());
        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task ReturnAStandardProblemForAnInvalidKey(string? header)
    {
        var caller = await SignInAsync(StakeholderId);
        UseDistinctRateLimitPartition(caller, 45);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{EndpointUrl.Receipts.DetailV1(Guid.NewGuid())}/export");
        if (header is not null)
        {
            request.Headers.Add("Idempotency-Key", header);
        }

        using var response = await caller.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        problem.RootElement.GetProperty("code").GetString().ShouldBe(FinancialDocumentErrorCodes.ExportIdempotencyKeyInvalid);
        problem.RootElement.GetProperty("correlationId").GetString().ShouldNotBeNullOrWhiteSpace();
        problem.RootElement.GetProperty("flowId").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    private static void UseDistinctRateLimitPartition(HttpClient client, int suffix) =>
        client.DefaultRequestHeaders.Add("X-Forwarded-For", $"198.51.100.{suffix}");
}
