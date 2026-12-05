using Microsoft.AspNetCore.Http;
using Shouldly;
using Identifiers = BackendProjectTemplate.WebAPI.Infrastructure.RequestIdentifiers;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.RequestIdentifiers;

public sealed class When_ResolvingFlowId_WithValidHeader_Should
{
    [Theory]
    [InlineData("019a8ef81b217c82b939d15c10773f13")]
    [InlineData("019a8ef8-1b21-7c82-b939-d15c10773f13")]
    [InlineData("checkout:step_2.retry-1")]
    public void ReuseTheIncomingFlowIdForTheWholeRequest(string incomingFlowId)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Flow-Id"] = incomingFlowId;

        var first = Identifiers.FlowId(httpContext);
        httpContext.Request.Headers["X-Flow-Id"] = "changed-after-resolution";
        var second = Identifiers.FlowId(httpContext);

        first.ShouldBe(incomingFlowId);
        second.ShouldBe(incomingFlowId);
    }
}
