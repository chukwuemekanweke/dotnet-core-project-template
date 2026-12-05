using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_RequestingProtectedEndpoint_WithoutCredentials_Should(ContainersFixture fixture)
    : WebApiIntegrationTestBase(fixture), IAsyncLifetime
{
    private const string W3CTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    private HttpResponseMessage? _response;

    public async Task InitializeAsync()
    {
        await InitializeClientAsync();
        Client.DefaultRequestHeaders.Add("X-Tenant-Id", Guid.CreateVersion7().ToString());
    }

    public async Task DisposeAsync()
    {
        _response?.Dispose();
        await DisposeClientAsync();
    }

    [Fact]
    public async Task ReturnAnAuthenticationRequiredProblemAndKeepTheChallenge()
    {
        await WhenRequestingSubscriptionAnalyticsAnonymously();
        await ThenAnAuthenticationRequiredProblemIsReturned();

        async Task WhenRequestingSubscriptionAnalyticsAnonymously()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, EndpointUrl.AdminSubscriptionAnalytics.SummaryV1);
            request.Headers.Add("traceparent", $"00-{W3CTraceId}-00f067aa0ba902b7-01");
            _response = await Client.SendAsync(request);
        }

        async Task ThenAnAuthenticationRequiredProblemIsReturned()
        {
            _response.ShouldNotBeNull();
            var problem = await _response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "authentication_required");
            _response.Headers.WwwAuthenticate.ShouldContain(header => header.Scheme == "Bearer");
            problem.GetProperty("type").GetString().ShouldStartWith("https://tools.ietf.org/html/rfc9110");
            problem.GetProperty("traceId").GetString()!.ShouldContain(W3CTraceId);
        }
    }
}
