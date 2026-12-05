using Shouldly;
using System.Net;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

/// <summary>Asserts the serialized API problem contract of a real HTTP response.</summary>
internal static class ProblemResponseAssertions
{
    public static async Task<JsonElement> ShouldBeProblemAsync(
        this HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(expectedStatus, body);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json", body);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement.Clone();
        root.GetProperty("status").GetInt32().ShouldBe((int)expectedStatus);
        root.GetProperty("code").GetString().ShouldBe(expectedCode);
        root.GetProperty("title").GetString().ShouldNotBeNullOrWhiteSpace();
        root.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        root.GetProperty("correlationId").GetString().ShouldNotBeNullOrWhiteSpace();
        body.ShouldNotContain("Exception", Case.Sensitive);
        body.ShouldNotContain("   at ", Case.Sensitive);

        return root;
    }
}
