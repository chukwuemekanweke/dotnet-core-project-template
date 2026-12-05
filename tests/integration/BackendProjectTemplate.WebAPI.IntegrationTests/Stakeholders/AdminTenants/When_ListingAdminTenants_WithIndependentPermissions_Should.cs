using BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using System.Net;
using System.Net.Http.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Stakeholders.AdminTenants;

/// <summary>
/// Grants permissions one at a time (instead of through static roles, which always combine several) to show
/// that <c>tenants.read</c> alone opens the tenant directory for analytics operators without allocation rights,
/// that legacy <c>subscriptions.allocate</c> callers keep access, and that no other permission does.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_ListingAdminTenants_WithIndependentPermissions_Should : AdminSubscriptionIntegrationTestBase
{
    private readonly GrantedPermissionService _permissions;
    private readonly string _token = $"ITP{Guid.CreateVersion7():N}"[..16];

    public When_ListingAdminTenants_WithIndependentPermissions_Should(ContainersFixture fixture)
        : this(fixture, new GrantedPermissionService())
    {
    }

    private When_ListingAdminTenants_WithIndependentPermissions_Should(
        ContainersFixture fixture,
        GrantedPermissionService permissions)
        : base(fixture, services =>
        {
            services.RemoveAll<IUserPermissionService>();
            services.AddSingleton<IUserPermissionService>(permissions);
        })
    {
        _permissions = permissions;
    }

    [Fact]
    public async Task AllowTenantsReadOrLegacyAllocateWithoutGrantingAllocationOrAnalytics()
    {
        // Given
        var activeTenantId = await AddTenantAsync($"{_token} Active");
        await AddTenantAsync($"{_token} Deleted", deleted: true);
        using (var anonymous = await Client.GetAsync(EndpointUrl.AdminTenants.V1))
        {
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        await AuthenticateAsync();

        // Then: no permission, or only unrelated read permissions, is forbidden.
        Grant();
        (await DirectoryStatusAsync()).ShouldBe(HttpStatusCode.Forbidden);
        Grant(ApplicationPermissions.Subscriptions.Read);
        (await DirectoryStatusAsync()).ShouldBe(HttpStatusCode.Forbidden);
        Grant(ApplicationPermissions.Subscriptions.AnalyticsRead);
        (await DirectoryStatusAsync()).ShouldBe(HttpStatusCode.Forbidden);

        // Then: tenants.read alone lists the same eligible (non-deleted) tenants, but grants neither allocation
        // nor analytics.
        Grant(ApplicationPermissions.Tenants.Read);
        var tenants = await ListAsync();
        tenants.Items.ShouldBe([new AdminTenantResponse(activeTenantId, $"{_token} Active")]);
        tenants.NextCursor.ShouldBeNull();
        (await AllocationStatusAsync()).ShouldBe(HttpStatusCode.Forbidden);
        (await AnalyticsStatusAsync()).ShouldBe(HttpStatusCode.Forbidden);

        // Then: an analytics-only operator (analytics + tenant lookup) can pick a tenant and narrow a report
        // with it, still without allocation rights.
        Grant(ApplicationPermissions.Subscriptions.AnalyticsRead, ApplicationPermissions.Tenants.Read);
        (await ListAsync()).Items.ShouldHaveSingleItem().Id.ShouldBe(activeTenantId);
        (await AnalyticsStatusAsync()).ShouldBe(HttpStatusCode.OK);
        (await AllocationStatusAsync()).ShouldBe(HttpStatusCode.Forbidden);

        // Then: existing allocation callers keep directory access through the compatibility policy.
        Grant(ApplicationPermissions.Subscriptions.Allocate);
        (await ListAsync()).Items.ShouldHaveSingleItem().Id.ShouldBe(activeTenantId);
        (await AnalyticsStatusAsync()).ShouldBe(HttpStatusCode.Forbidden);

        // Then: revoking the grant converges on the next request.
        Grant();
        (await DirectoryStatusAsync()).ShouldBe(HttpStatusCode.Forbidden);
    }

    private void Grant(params string[] permissions) => _permissions.Grant(AdminUserId, permissions);

    private async Task<HttpStatusCode> DirectoryStatusAsync()
    {
        using var client = CreateClientWithoutStepUpProof();
        using var response = await client.GetAsync($"{EndpointUrl.AdminTenants.V1}?search={_token}&limit=10");
        return response.StatusCode;
    }

    private async Task<ListAdminTenantsResult> ListAsync()
    {
        using var client = CreateClientWithoutStepUpProof();
        using var response = await client.GetAsync($"{EndpointUrl.AdminTenants.V1}?search={_token}&limit=10");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ListAdminTenantsResult>())!;
    }

    /// <summary>Uses the step-up-aware client, so a 403 can only come from the permission policy.</summary>
    private async Task<HttpStatusCode> AllocationStatusAsync()
    {
        using var response = await AllocateAsync(TenantAllocation());
        return response.StatusCode;
    }

    private async Task<HttpStatusCode> AnalyticsStatusAsync()
    {
        using var client = CreateClientWithoutStepUpProof();
        using var response = await client.GetAsync(
            $"{EndpointUrl.AdminSubscriptionAnalytics.SummaryV1}?tenantId={TargetTenantId}");
        return response.StatusCode;
    }
}
