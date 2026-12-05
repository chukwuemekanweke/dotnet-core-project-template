using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_QueryingSubscriptionAnalytics_WithInvalidFilters_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnAValidationFailedProblemWithTheFieldErrors()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);
        var query = $"?planId={Guid.Empty}&ownerType=Robot";

        foreach (var endpoint in new[]
                 {
                     EndpointUrl.AdminSubscriptionAnalytics.SummaryV1,
                     EndpointUrl.AdminSubscriptionAnalytics.RenewalsV1,
                     EndpointUrl.AdminSubscriptionAnalytics.TimelineV1
                 })
        {
            using var response = await Client.GetAsync(endpoint + query);

            var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
            var errors = problem.GetProperty("errors");
            errors.GetProperty("PlanId")[0].GetString().ShouldBe("PlanId must not be an empty GUID.");
            errors.GetProperty("OwnerType")[0].GetString().ShouldBe("OwnerType must be Tenant or Stakeholder.");
        }
    }
}
