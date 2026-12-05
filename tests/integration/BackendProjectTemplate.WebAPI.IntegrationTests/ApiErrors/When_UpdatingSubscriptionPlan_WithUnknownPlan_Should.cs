using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptionPlans;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Shouldly;
using System.Net;
using System.Net.Http.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_UpdatingSubscriptionPlan_WithUnknownPlan_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnANotFoundProblemAndKeepTheDetail()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);

        using var response = await Client.PutAsJsonAsync(
            EndpointUrl.AdminSubscriptionPlans.PlanV1(Guid.CreateVersion7()),
            new UpdateSubscriptionPlanRequest("Gold Plus", [new("Monthly", 110000m)]));

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "subscription_plan_not_found");
        problem.GetProperty("type").GetString().ShouldStartWith("https://tools.ietf.org/html/rfc9110");
        problem.GetProperty("detail").GetString().ShouldNotBeNullOrWhiteSpace();
    }
}
