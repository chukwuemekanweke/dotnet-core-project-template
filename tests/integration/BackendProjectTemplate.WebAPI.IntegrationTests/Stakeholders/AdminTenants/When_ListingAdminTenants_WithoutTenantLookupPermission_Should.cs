using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Stakeholders.AdminTenants;

[Collection(nameof(ContainersCollection))]
public sealed class When_ListingAdminTenants_WithoutTenantLookupPermission_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    [Fact]
    public async Task RejectRolesWithoutTenantLookupAndNeverRequireStepUpMfa()
    {
        using (var anonymous = await Client.GetAsync(EndpointUrl.AdminTenants.V1))
        {
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        await AuthenticateAsync();
        (await StatusWithoutStepUpProofAsync()).ShouldBe(HttpStatusCode.Forbidden);

        // SupportAgent holds subscriptions.read and ComplianceOfficer users.read, but neither holds tenants.read
        // or subscriptions.allocate.
        await GrantRoleAsync(ApplicationRoles.SupportAgent);
        (await StatusWithoutStepUpProofAsync()).ShouldBe(HttpStatusCode.Forbidden);
        await RevokeRoleAsync(ApplicationRoles.SupportAgent);

        await GrantRoleAsync(ApplicationRoles.ComplianceOfficer);
        (await StatusWithoutStepUpProofAsync()).ShouldBe(HttpStatusCode.Forbidden);
        await RevokeRoleAsync(ApplicationRoles.ComplianceOfficer);

        await GrantRoleAsync(ApplicationRoles.FinanceOfficer);
        (await StatusWithoutStepUpProofAsync()).ShouldBe(HttpStatusCode.OK);
        await RevokeRoleAsync(ApplicationRoles.FinanceOfficer);

        await GrantRoleAsync(ApplicationRoles.Administrator);
        (await StatusWithoutStepUpProofAsync()).ShouldBe(HttpStatusCode.OK);
        await RevokeRoleAsync(ApplicationRoles.Administrator);

        (await StatusWithoutStepUpProofAsync()).ShouldBe(HttpStatusCode.Forbidden);
    }

    private async Task<HttpStatusCode> StatusWithoutStepUpProofAsync()
    {
        using var client = CreateClientWithoutStepUpProof();
        using var response = await client.GetAsync($"{EndpointUrl.AdminTenants.V1}?limit=1");
        return response.StatusCode;
    }
}
