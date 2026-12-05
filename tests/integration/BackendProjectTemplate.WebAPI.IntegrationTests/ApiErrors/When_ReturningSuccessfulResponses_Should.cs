using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_ReturningSuccessfulResponses_Should(ContainersFixture fixture)
    : WebApiIntegrationTestBase(fixture), IAsyncLifetime
{
    private HttpResponseMessage? _rootResponse;
    private HttpResponseMessage? _healthResponse;

    public async Task InitializeAsync() => await InitializeClientAsync();

    public async Task DisposeAsync()
    {
        _rootResponse?.Dispose();
        _healthResponse?.Dispose();
        await DisposeClientAsync();
    }

    [Fact]
    public async Task LeaveNonProblemBodiesUntouched()
    {
        await WhenRequestingNonProblemEndpoints();
        await ThenTheBodiesAreUnchanged();

        async Task WhenRequestingNonProblemEndpoints()
        {
            _rootResponse = await Client.GetAsync("/");
            _healthResponse = await Client.GetAsync("/health");
        }

        async Task ThenTheBodiesAreUnchanged()
        {
            _rootResponse.ShouldNotBeNull();
            _rootResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
            _rootResponse.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");
            using var root = JsonDocument.Parse(await _rootResponse.Content.ReadAsStringAsync());
            root.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["service", "status"]);

            _healthResponse.ShouldNotBeNull();
            _healthResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
            _healthResponse.Content.Headers.ContentType?.MediaType.ShouldBe("text/plain");
            (await _healthResponse.Content.ReadAsStringAsync()).ShouldBe("Healthy");
        }
    }
}
