using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_EndpointThrowsUnexpectedException_Should(ContainersFixture fixture)
    : WebApiIntegrationTestBase(
        fixture,
        configureServices: services => services.AddControllers().AddApplicationPart(typeof(ApiErrorsTestController).Assembly)),
        IAsyncLifetime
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
    public async Task ReturnAnInternalErrorProblemWithoutLeakingInternals()
    {
        await WhenTheEndpointThrows();
        await ThenAnInternalErrorProblemIsReturned();

        async Task WhenTheEndpointThrows()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ApiErrorsTestController.UnexpectedFailureV1);
            request.Headers.Add("X-Flow-Id", "incident-flow-1");
            _response = await Client.SendAsync(request);
        }

        async Task ThenAnInternalErrorProblemIsReturned()
        {
            _response.ShouldNotBeNull();
            var problem = await _response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "internal_error");
            problem.GetProperty("flowId").GetString().ShouldBe("incident-flow-1");
            problem.GetProperty("title").GetString().ShouldBe("Request failed");
            problem.GetProperty("detail").GetString()
                .ShouldBe("An unexpected error occurred while processing your request. Please try again later.");
            var body = await _response.Content.ReadAsStringAsync();
            body.ShouldNotContain(ApiErrorsTestController.SensitiveDetail);
            body.ShouldNotContain("InvalidOperationException");
            body.ShouldNotContain("Database connection failed");
        }
    }
}
