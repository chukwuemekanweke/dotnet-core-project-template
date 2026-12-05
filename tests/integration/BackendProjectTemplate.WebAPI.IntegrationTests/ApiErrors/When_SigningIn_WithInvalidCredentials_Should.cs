using BackendProjectTemplate.WebAPI.Features.Authentication.Sessions;
using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;
using System.Net.Http.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_SigningIn_WithInvalidCredentials_Should(ContainersFixture fixture)
    : WebApiIntegrationTestBase(fixture), IAsyncLifetime
{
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
    public async Task ReturnTheExistingAuthenticationCodeAndMessage()
    {
        await WhenSigningInWithAnUnknownAccount();
        await ThenTheInvalidCredentialsProblemIsReturned();

        async Task WhenSigningInWithAnUnknownAccount()
        {
            _response = await Client.PostAsJsonAsync(
                EndpointUrl.Sessions.V1,
                new SignInRequest($"missing-{Guid.CreateVersion7():N}@example.com", "WrongPassword123!"));
        }

        async Task ThenTheInvalidCredentialsProblemIsReturned()
        {
            _response.ShouldNotBeNull();
            var problem = await _response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "invalid_credentials");
            problem.GetProperty("title").GetString().ShouldBe("Invalid credentials");
            problem.GetProperty("detail").GetString().ShouldBe("The supplied email or password is invalid.");
        }
    }
}
