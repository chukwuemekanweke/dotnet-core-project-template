using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Shouldly;
using System.Net;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_QueryingSubscriptionAnalytics_WithMalformedQuery_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnTheAutomaticModelBindingProblemAsValidationFailed()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);

        using var response = await Client.GetAsync($"{EndpointUrl.AdminSubscriptionAnalytics.SummaryV1}?from=not-a-date");

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.GetProperty("type").GetString().ShouldStartWith("https://tools.ietf.org/html/rfc9110");
        problem.GetProperty("errors").EnumerateObject()
            .ShouldContain(error => error.Name.Equals("From", StringComparison.OrdinalIgnoreCase) &&
                error.Value.ValueKind == JsonValueKind.Array && error.Value.GetArrayLength() > 0);
    }
}
