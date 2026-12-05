using BackendProjectTemplate.Application.Subscriptions.Features.AllocateSubscription;
using BackendProjectTemplate.Domain.Auditing;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Persistence;
using BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptions;
using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.Net;
using System.Net.Http.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

/// <summary>
/// The correlationId a client sees on a problem is the same request id that audit rows and outbox messages
/// store, and the flowId follows the request into both, so a support report can be traced end to end.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_CorrelatingRequest_AcrossAuditAndOutbox_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(
        fixture,
        services => services.AddSingleton<IStartupFilter, FixedRequestIdStartupFilter>())
{
    [Fact]
    public async Task UseTheRequestIdentifiersForProblemsAuditRowsAndOutboxMessages()
    {
        await GrantRoleAsync(ApplicationRoles.Administrator);
        await AuthenticateAsync();

        var allocatedRequestId = $"it-request-{Guid.CreateVersion7():N}";
        var allocatedFlowId = $"it-flow-{Guid.CreateVersion7():N}";
        using var allocated = await SendAllocationAsync(TenantAllocation(), allocatedRequestId, allocatedFlowId);
        allocated.StatusCode.ShouldBe(HttpStatusCode.Created, await allocated.Content.ReadAsStringAsync());
        allocated.Headers.GetValues("X-Flow-Id").ShouldBe([allocatedFlowId]);
        var subscriptionId = (await allocated.Content.ReadFromJsonAsync<AllocateSubscriptionResponse>())!.SubscriptionId;

        var rejectedRequestId = $"it-request-{Guid.CreateVersion7():N}";
        var rejectedFlowId = $"it-flow-{Guid.CreateVersion7():N}";
        using var rejected = await SendAllocationAsync(
            TenantAllocation() with { PlanId = Guid.CreateVersion7() },
            rejectedRequestId,
            rejectedFlowId);
        var problem = await rejected.ShouldBeProblemAsync(HttpStatusCode.NotFound, "subscription_plan_not_found");
        problem.GetProperty("correlationId").GetString().ShouldBe(rejectedRequestId);
        problem.GetProperty("flowId").GetString().ShouldBe(rejectedFlowId);

        using var scope = CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var audit = await dbContext.AdministrativeAudits.AsNoTracking()
            .SingleAsync(item => item.CorrelationId == allocatedRequestId);
        audit.Action.ShouldBe(AdministrativeAuditActions.Subscriptions.Allocated);
        audit.TargetId.ShouldBe(subscriptionId);
        audit.FlowId.ShouldBe(allocatedFlowId);

        var outboxMessages = await dbContext.OutboxMessages.AsNoTracking()
            .Where(item => item.CorrelationId == allocatedRequestId)
            .ToListAsync();
        outboxMessages.ShouldNotBeEmpty();
        outboxMessages.ShouldContain(item => item.Payload.Contains(subscriptionId.ToString()));
        outboxMessages.ShouldAllBe(item => item.Payload.Contains(allocatedFlowId));
        outboxMessages.ShouldAllBe(item => item.ActivityId != null && item.ActivityId != allocatedRequestId);

        (await dbContext.AdministrativeAudits.AnyAsync(item => item.CorrelationId == rejectedRequestId)).ShouldBeFalse();
        (await dbContext.OutboxMessages.AnyAsync(item => item.CorrelationId == rejectedRequestId)).ShouldBeFalse();
    }

    private async Task<HttpResponseMessage> SendAllocationAsync(
        AllocateSubscriptionRequest allocation,
        string requestId,
        string flowId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, EndpointUrl.AdminSubscriptions.AllocationsV1)
        {
            Content = JsonContent.Create(allocation)
        };
        request.Headers.Add(FixedRequestIdStartupFilter.HeaderName, requestId);
        request.Headers.Add("X-Flow-Id", flowId);
        return await Client.SendAsync(request);
    }
}
