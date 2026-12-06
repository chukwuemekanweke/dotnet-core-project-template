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
            foreach (var property in new[] { "type", "title", "status", "detail", "code", "traceId", "correlationId", "flowId", "errors" })
            {
                properties.TryGetProperty(property, out _).ShouldBeTrue(property);
            }

            var required = schema.GetProperty("required").EnumerateArray().Select(item => item.GetString()).ToArray();
            required.ShouldContain("code");
            required.ShouldContain("correlationId");
            required.ShouldContain("flowId");
            required.ShouldNotContain("traceId");

            var paths = root.GetProperty("paths");
            foreach (var path in paths.EnumerateObject().Where(path => !path.Name.Contains("/webhooks/", StringComparison.Ordinal)))
            {
                foreach (var operation in path.Value.EnumerateObject())
                {
                    if (!operation.Value.TryGetProperty("responses", out var responses))
                    {
                        continue;
                    }

                    foreach (var response in responses.EnumerateObject().Where(response => IsErrorResponse(response.Name)))
                    {
                        var content = response.Value.GetProperty("content");
                        content.EnumerateObject().Select(media => media.Name).ShouldBe(
                            ["application/problem+json"],
                            $"{operation.Name.ToUpperInvariant()} {path.Name} {response.Name}");
                        content.GetProperty("application/problem+json").GetProperty("schema").GetProperty("$ref").GetString()
                            .ShouldBe("#/components/schemas/ApiProblemDetails");
                    }
                }
            }

            var summary = paths.GetProperty("/api/v1/admin/subscriptions/analytics/summary").GetProperty("get");
            summary.GetProperty("responses").GetProperty("default").GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema").GetProperty("$ref").GetString()
                .ShouldBe("#/components/schemas/ApiProblemDetails");

            var webhook = paths.GetProperty("/api/v1/payments/webhooks/credo").GetProperty("post");
            webhook.GetProperty("responses").TryGetProperty("default", out _).ShouldBeFalse();
            foreach (var response in webhook.GetProperty("responses").EnumerateObject())
            {
                if (response.Value.TryGetProperty("content", out var content))
                {
                    content.TryGetProperty("application/problem+json", out _).ShouldBeFalse(response.Name);
                }
            }
        }
    }

    [Fact]
    public async Task DescribeTheCurrentPermissionsResponseAndItsProblems()
    {
        using var response = await Client.GetAsync("/openapi/v1.json");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        var responses = root.GetProperty("paths").GetProperty("/api/v1/authentication/me/permissions")
            .GetProperty("get").GetProperty("responses");
        var schemaReference = responses.GetProperty("200").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("$ref").GetString();
        schemaReference.ShouldBe("#/components/schemas/CurrentPermissionsResponse");
        root.GetProperty("components").GetProperty("schemas").GetProperty("CurrentPermissionsResponse")
            .GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .ShouldBe(["isAdminPortalEligible", "roles", "permissions"], ignoreOrder: true);
        foreach (var status in new[] { "400", "401", "403", "500" })
        {
            responses.GetProperty(status).GetProperty("content").GetProperty("application/problem+json")
                .GetProperty("schema").GetProperty("$ref").GetString()
                .ShouldBe("#/components/schemas/ApiProblemDetails", status);
        }
    }

    private static bool IsErrorResponse(string statusCode) =>
        statusCode == "default" || (int.TryParse(statusCode, out var status) && status >= 400);
}
