using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_RequestingApi_WithoutTenantHeader_Should(ContainersFixture fixture)
    : WebApiIntegrationTestBase(fixture), IAsyncLifetime
{
    private HttpResponseMessage? _response;

    public async Task InitializeAsync() => await InitializeClientAsync();

    public async Task DisposeAsync()
    {
        _response?.Dispose();
        await DisposeClientAsync();
    }

    [Fact]
    public async Task ReturnATenantHeaderRequiredProblem()
    {
        await WhenRequestingWithoutTheTenantHeader();
        await ThenATenantHeaderRequiredProblemIsReturned();

        async Task WhenRequestingWithoutTheTenantHeader()
        {
            _response = await Client.GetAsync(EndpointUrl.AdminSubscriptionAnalytics.SummaryV1);
        }

        async Task ThenATenantHeaderRequiredProblemIsReturned()
        {
            _response.ShouldNotBeNull();
            var problem = await _response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "tenant_header_required");
            problem.GetProperty("title").GetString().ShouldBe("Missing tenant identifier");
            problem.GetProperty("detail").GetString().ShouldBe("The X-Tenant-Id header is required.");
        }
    }
}
