using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptionPlans;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Shouldly;
using System.Net;
using System.Net.Http.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_CreatingSubscriptionPlan_WithDuplicateCode_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnTheSpecificConflictCode()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);
        var code = $"{PlanCodePrefix}_DUP";
        using (var created = await Client.PostAsJsonAsync(
                   EndpointUrl.AdminSubscriptionPlans.V1,
                   new CreateSubscriptionPlanRequest(code, "Gold", [new("Monthly", 90000m)], CurrencyId)))
        {
            created.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        using var duplicate = await Client.PostAsJsonAsync(
            EndpointUrl.AdminSubscriptionPlans.V1,
            new CreateSubscriptionPlanRequest(code, "Gold again", [new("Monthly", 90000m)], CurrencyId));

        var problem = await duplicate.ShouldBeProblemAsync(HttpStatusCode.Conflict, "subscription_plan_code_conflict");
        problem.GetProperty("type").GetString().ShouldStartWith("https://tools.ietf.org/html/rfc9110");
    }
}
