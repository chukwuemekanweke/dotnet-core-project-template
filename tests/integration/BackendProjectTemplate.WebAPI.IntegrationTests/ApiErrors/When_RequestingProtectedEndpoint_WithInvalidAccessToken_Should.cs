using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;
using System.Net.Http.Headers;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_RequestingProtectedEndpoint_WithInvalidAccessToken_Should(ContainersFixture fixture)
    : WebApiIntegrationTestBase(fixture), IAsyncLifetime
{
    private const string InvalidToken = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJub2JvZHkifQ.invalid-signature";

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
    public async Task ReturnAnInvalidAccessTokenProblemWithTheBearerChallenge()
    {
        await WhenRequestingWithAnInvalidToken();
        await ThenAnInvalidAccessTokenProblemIsReturned();

        async Task WhenRequestingWithAnInvalidToken()
        {
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", InvalidToken);
            _response = await Client.GetAsync(EndpointUrl.AdminSubscriptionAnalytics.SummaryV1);
        }

        async Task ThenAnInvalidAccessTokenProblemIsReturned()
        {
            _response.ShouldNotBeNull();
            await _response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "invalid_access_token");
            _response.Headers.WwwAuthenticate.ShouldContain(header =>
                header.Scheme == "Bearer" && header.Parameter != null && header.Parameter.Contains("invalid_token"));
            (await _response.Content.ReadAsStringAsync()).ShouldNotContain(InvalidToken);
        }
    }
}
