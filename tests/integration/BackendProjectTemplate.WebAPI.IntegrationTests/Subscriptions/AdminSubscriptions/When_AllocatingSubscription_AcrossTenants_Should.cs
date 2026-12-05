using BackendProjectTemplate.Domain.Auditing;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.Net;
using System.Net.Http.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;

/// <summary>
/// Administrators have global tenant scope: allocation targets any eligible tenant, including the
/// administrator's own, while the audit record keeps the acting and affected tenants apart.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_AllocatingSubscription_AcrossTenants_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    [Fact]
    public async Task AllocateToOwnAndOtherTenantsAndRejectMissingOrDeletedTenants()
    {
        await GrantRoleAsync(ApplicationRoles.Administrator);
        await AuthenticateAsync();
        var deletedTenantId = await AddTenantAsync("Deleted allocation tenant", deleted: true);

        var own = await AllocateSuccessfullyAsync(TenantAllocation() with { TenantId = AdminTenantId });
        var other = await AllocateSuccessfullyAsync(TenantAllocation());

        using (var unknown = await AllocateAsync(TenantAllocation() with { TenantId = Guid.CreateVersion7() }))
        {
            unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        using (var deleted = await AllocateAsync(TenantAllocation() with { TenantId = deletedTenantId }))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        using (var client = CreateClientWithoutStepUpProof())
        using (var withoutProof = await client.PostAsJsonAsync(EndpointUrl.AdminSubscriptions.AllocationsV1, TenantAllocation()))
        {
            withoutProof.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using var scope = CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await dbContext.BillingAccounts.SingleAsync(item => item.Id == own.BillingAccountId)).TenantId.ShouldBe(AdminTenantId);
        (await dbContext.BillingAccounts.SingleAsync(item => item.Id == other.BillingAccountId)).TenantId.ShouldBe(TargetTenantId);
        (await dbContext.SubscriptionAllocations.CountAsync(item => item.TenantId == TargetTenantId)).ShouldBe(1);
        var audits = await dbContext.AdministrativeAudits
            .Where(item => item.ActorUserId == AdminUserId && item.Action == AdministrativeAuditActions.Subscriptions.Allocated)
            .ToListAsync();
        audits.Count.ShouldBe(2);
        audits.ShouldAllBe(item => item.ActorTenantId == AdminTenantId);
        audits.Select(item => item.TargetTenantId).ShouldBe([AdminTenantId, TargetTenantId], ignoreOrder: true);
    }
}
