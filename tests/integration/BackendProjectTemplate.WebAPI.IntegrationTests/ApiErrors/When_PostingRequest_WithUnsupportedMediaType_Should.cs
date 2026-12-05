using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;
using System.Text;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_PostingRequest_WithUnsupportedMediaType_Should(ContainersFixture fixture)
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
    public async Task ReturnAnUnsupportedMediaTypeProblem()
    {
        await WhenPostingPlainText();
        await ThenAnUnsupportedMediaTypeProblemIsReturned();

        async Task WhenPostingPlainText()
        {
            _response = await Client.PostAsync(
                EndpointUrl.Registrations.V1,
                new StringContent("email=someone@example.com", Encoding.UTF8, "text/plain"));
        }

        async Task ThenAnUnsupportedMediaTypeProblemIsReturned()
        {
            _response.ShouldNotBeNull();
            await _response.ShouldBeProblemAsync(HttpStatusCode.UnsupportedMediaType, "unsupported_media_type");
        }
    }
}
