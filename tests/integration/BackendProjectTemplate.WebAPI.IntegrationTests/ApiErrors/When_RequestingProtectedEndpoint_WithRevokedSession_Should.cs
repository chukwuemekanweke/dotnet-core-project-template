using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_RequestingProtectedEndpoint_WithRevokedSession_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnASessionInactiveProblemWithTheForbiddenStatus()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);
        using (var logout = await Client.PostAsync(EndpointUrl.Sessions.LogoutV1, content: null))
        {
            logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var response = await Client.GetAsync(EndpointUrl.AdminSubscriptionAnalytics.SummaryV1);

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "session_inactive");
    }
}
