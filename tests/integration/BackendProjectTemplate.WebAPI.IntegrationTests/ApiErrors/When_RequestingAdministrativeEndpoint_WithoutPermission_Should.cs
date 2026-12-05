using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_RequestingAdministrativeEndpoint_WithoutPermission_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnAForbiddenProblem()
    {
        await AuthenticateAsync();

        using var response = await Client.GetAsync(EndpointUrl.AdminSubscriptionAnalytics.SummaryV1);

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "forbidden");
        problem.GetProperty("type").GetString().ShouldStartWith("https://tools.ietf.org/html/rfc9110");
        response.Headers.WwwAuthenticate.ShouldBeEmpty();
    }
}
