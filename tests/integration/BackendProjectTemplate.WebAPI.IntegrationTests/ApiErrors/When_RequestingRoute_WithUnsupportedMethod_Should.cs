using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_RequestingRoute_WithUnsupportedMethod_Should(ContainersFixture fixture)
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
    public async Task ReturnAMethodNotAllowedProblemAndKeepTheAllowHeader()
    {
        await WhenDeletingAReadOnlyResourceWithoutATenant();
        await ThenAMethodNotAllowedProblemIsReturned();

        async Task WhenDeletingAReadOnlyResourceWithoutATenant()
        {
            _response = await Client.DeleteAsync(EndpointUrl.AdminSubscriptionAnalytics.SummaryV1);
        }

        async Task ThenAMethodNotAllowedProblemIsReturned()
        {
            _response.ShouldNotBeNull();
            await _response.ShouldBeProblemAsync(HttpStatusCode.MethodNotAllowed, "method_not_allowed");
            _response.Content.Headers.Allow.ShouldContain("GET");
        }
    }
}
