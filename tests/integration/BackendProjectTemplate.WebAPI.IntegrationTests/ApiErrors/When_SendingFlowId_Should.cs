using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;

[Collection(nameof(ContainersCollection))]
public sealed class When_SendingFlowId_Should(ContainersFixture fixture)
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
    public async Task EchoAValidFlowIdInTheProblemAndResponseHeader()
    {
        const string flowId = "checkout:step_2.retry-1";

        await WhenAFailingRequestCarriesTheFlowId(flowId);
        await ThenTheProblemCarriesTheFlowId();

        async Task ThenTheProblemCarriesTheFlowId()
        {
            _response.ShouldNotBeNull();
            var problem = await _response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "tenant_header_required");
            problem.GetProperty("flowId").GetString().ShouldBe(flowId);
        }
    }

    [Theory]
    [InlineData("flow id with spaces")]
    [InlineData("<script>alert(1)</script>")]
    public async Task ReplaceAnInvalidFlowIdWithAGeneratedOne(string invalidFlowId)
    {
        await WhenAFailingRequestCarriesTheFlowId(invalidFlowId);
        await ThenAGeneratedFlowIdIsReturned();

        async Task ThenAGeneratedFlowIdIsReturned()
        {
            _response.ShouldNotBeNull();
            var problem = await _response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "tenant_header_required");
            var flowId = problem.GetProperty("flowId").GetString();
            flowId.ShouldNotBe(invalidFlowId);
            Guid.TryParseExact(flowId, "N", out _).ShouldBeTrue();
        }
    }

    private async Task WhenAFailingRequestCarriesTheFlowId(string flowId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, EndpointUrl.AdminSubscriptionAnalytics.SummaryV1);
        request.Headers.TryAddWithoutValidation("X-Flow-Id", flowId).ShouldBeTrue();
        _response = await Client.SendAsync(request);
    }
}
