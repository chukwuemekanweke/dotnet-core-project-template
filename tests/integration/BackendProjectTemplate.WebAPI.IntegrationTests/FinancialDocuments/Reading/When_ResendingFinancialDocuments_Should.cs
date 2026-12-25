using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using System.Net;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments.Reading;

[Collection(nameof(ContainersCollection))]
public sealed class When_ResendingFinancialDocuments_Should(ContainersFixture fixture)
    : FinancialDocumentReadIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnAStandardProblemWhenTheReceiptSnapshotHasNoEmail()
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
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{EndpointUrl.Receipts.DetailV1(purchase.ReceiptId)}/resend")
        {
            Headers = { { "Idempotency-Key", Guid.NewGuid().ToString() } }
        };
        using var response = await caller.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        problem.RootElement.GetProperty("code").GetString().ShouldBe(FinancialDocumentErrorCodes.ResendRecipientUnavailable);
    }

    [Fact]
    public async Task EnforceAuthenticationAndTenantScopeBeforeResending()
    {
        var purchase = await CreatePaidPurchaseAsync(StakeholderAccountId, StakeholderId);
        var url = $"{EndpointUrl.Invoices.DetailV1(purchase.InvoiceId)}/resend";
        using var anonymous = CreateRawClient();
        anonymous.DefaultRequestHeaders.Add("X-Tenant-Id", TenantId.ToString());
        var foreign = await SignInAsync(ForeignStakeholderId, ForeignTenantId);
        var colleague = await SignInAsync(OtherStakeholderId);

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
    public async Task AcceptConcurrentAndRepeatedRequestsWithOneOutboxMessagePerKey()
    {
        var purchase = await CreatePaidPurchaseAsync(TenantAccountId, StakeholderId);
        var caller = await SignInAsync(OtherStakeholderId);
        var url = $"{EndpointUrl.Invoices.DetailV1(purchase.InvoiceId)}/resend";
        var key = Guid.NewGuid();
        var messageId = NotificationMessageId.Derive(purchase.InvoiceId, NotificationType.SubscriptionInvoice, $"resend:invoice:{key:N}");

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
        var payload = await QueryAsync(db => db.OutboxMessages
            .Where(message => message.MessageId == messageId)
            .Select(message => message.Payload).SingleAsync());
        payload.ShouldContain(EmailOf(StakeholderId));
        payload.ShouldNotContain(EmailOf(OtherStakeholderId));
        payload.ShouldContain(purchase.InvoiceId.ToString());
        payload.ShouldNotContain("https://");

        var secondKey = Guid.NewGuid();
        using var second = await SendAsync(secondKey);
        second.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var secondId = NotificationMessageId.Derive(purchase.InvoiceId, NotificationType.SubscriptionInvoice, $"resend:invoice:{secondKey:N}");
        (await QueryAsync(db => db.OutboxMessages.CountAsync(message => message.MessageId == messageId || message.MessageId == secondId)))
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
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{EndpointUrl.Receipts.DetailV1(Guid.NewGuid())}/resend");
        if (header is not null)
        {
            request.Headers.Add("Idempotency-Key", header);
        }

        using var response = await caller.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        problem.RootElement.GetProperty("code").GetString().ShouldBe(FinancialDocumentErrorCodes.ResendIdempotencyKeyInvalid);
        problem.RootElement.GetProperty("correlationId").GetString().ShouldNotBeNullOrWhiteSpace();
        problem.RootElement.GetProperty("flowId").GetString().ShouldNotBeNullOrWhiteSpace();
    }
}
