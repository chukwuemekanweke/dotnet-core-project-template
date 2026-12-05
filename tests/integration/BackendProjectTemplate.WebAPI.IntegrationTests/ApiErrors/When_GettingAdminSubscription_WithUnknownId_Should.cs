using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_GettingAdminSubscription_WithUnknownId_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnASubscriptionNotFoundProblem()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);

        using var response = await Client.GetAsync(EndpointUrl.AdminSubscriptions.DetailV1(Guid.CreateVersion7()));

        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "subscription_not_found");
    }
}
