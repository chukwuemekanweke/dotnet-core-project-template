using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_RequestingUnknownRoute_Should(ContainersFixture fixture)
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
    public async Task ReturnANotFoundProblemInsteadOfATenantError()
    {
        await WhenRequestingAnUnknownRouteWithoutATenant();
        await ThenANotFoundProblemIsReturned();

        async Task WhenRequestingAnUnknownRouteWithoutATenant()
        {
            _response = await Client.GetAsync("/api/v1/does-not-exist");
        }

        async Task ThenANotFoundProblemIsReturned()
        {
            _response.ShouldNotBeNull();
            var problem = await _response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "not_found");
            problem.GetProperty("title").GetString().ShouldBe("Not Found");
        }
    }
}
