using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_RequestingUnsupportedApiVersion_Should(ContainersFixture fixture)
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
    public async Task ReturnANotFoundProblem()
    {
        await WhenRequestingAVersionThatDoesNotExist();
        await ThenANotFoundProblemIsReturned();

        async Task WhenRequestingAVersionThatDoesNotExist()
        {
            _response = await Client.GetAsync("/api/v99/admin/subscriptions/analytics/summary");
        }

        async Task ThenANotFoundProblemIsReturned()
        {
            _response.ShouldNotBeNull();
            await _response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "not_found");
        }
    }
}
