using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_GettingOpenApiDocument_Should(ContainersFixture fixture)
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
    public async Task DescribeTheProblemContractAsTheDefaultErrorResponse()
    {
        await WhenRequestingTheDocument();
        await ThenTheProblemContractIsDocumented();

        async Task WhenRequestingTheDocument()
        {
            _response = await Client.GetAsync("/openapi/v1.json");
        }

        async Task ThenTheProblemContractIsDocumented()
        {
            _response.ShouldNotBeNull();
            _response.StatusCode.ShouldBe(HttpStatusCode.OK);
            using var document = JsonDocument.Parse(await _response.Content.ReadAsStringAsync());
            var root = document.RootElement;

            var schema = root.GetProperty("components").GetProperty("schemas").GetProperty("ApiProblemDetails");
            var properties = schema.GetProperty("properties");
            foreach (var property in new[] { "type", "title", "status", "detail", "code", "traceId", "correlationId", "errors" })
            {
                properties.TryGetProperty(property, out _).ShouldBeTrue(property);
            }

            var paths = root.GetProperty("paths");
            var summary = paths.GetProperty("/api/v1/admin/subscriptions/analytics/summary").GetProperty("get");
            summary.GetProperty("responses").GetProperty("default").GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema").GetProperty("$ref").GetString()
                .ShouldBe("#/components/schemas/ApiProblemDetails");

            var webhook = paths.GetProperty("/api/v1/payments/webhooks/credo").GetProperty("post");
            webhook.GetProperty("responses").TryGetProperty("default", out _).ShouldBeFalse();
        }
    }
}
