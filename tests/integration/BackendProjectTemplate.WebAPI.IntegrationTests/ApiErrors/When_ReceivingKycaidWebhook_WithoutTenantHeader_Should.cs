using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;
using System.Text;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

/// <summary>
/// KYCAID calls the webhook without an <c>X-Tenant-Id</c> header, so the tenant check must not reject it, and
/// the receiver keeps its plain-text provider contract instead of a problem body.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_ReceivingKycaidWebhook_WithoutTenantHeader_Should(ContainersFixture fixture)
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
    public async Task ReachTheReceiverAndKeepThePlainTextContract()
    {
        await WhenKycaidPostsAnUnsignedCallbackWithoutATenant();
        await ThenTheReceiverRejectsTheSignatureInPlainText();

        async Task WhenKycaidPostsAnUnsignedCallbackWithoutATenant()
        {
            _response = await Client.PostAsync(
                "/api/v1/webhooks/kycaid",
                new StringContent("{\"type\":\"VERIFICATION_COMPLETED\"}", Encoding.UTF8, "application/json"));
        }

        async Task ThenTheReceiverRejectsTheSignatureInPlainText()
        {
            _response.ShouldNotBeNull();
            var body = await _response.Content.ReadAsStringAsync();
            _response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, body);
            _response.Content.Headers.ContentType?.MediaType.ShouldNotBe("application/problem+json");
            body.ShouldContain("Invalid signature.");
            body.ShouldNotContain("tenant_header_required");
        }
    }
}
