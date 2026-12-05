using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Shouldly;
using Identifiers = BackendProjectTemplate.WebAPI.Infrastructure.RequestIdentifiers;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.RequestIdentifiers;

public sealed class When_ResolvingFlowId_WithInvalidHeader_Should
{
    public static TheoryData<string[]> InvalidFlowIds => new()
    {
        { [new string('a', Identifiers.MaxFlowIdLength + 1)] },
        { ["flow id with spaces"] },
        { ["<script>alert(1)</script>"] },
        { ["flow\tid"] },
        { ["first", "second"] }
    };

    [Theory]
    [MemberData(nameof(InvalidFlowIds))]
    public void ReplaceItWithAGeneratedFlowIdThatIsReusedForTheRequest(string[] incomingValues)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Flow-Id"] = new StringValues(incomingValues);

        var flowId = Identifiers.FlowId(httpContext);

        incomingValues.ShouldNotContain(flowId);
        Guid.TryParseExact(flowId, "N", out var parsed).ShouldBeTrue();
        parsed.Version.ShouldBe(7);
        Identifiers.FlowId(httpContext).ShouldBe(flowId);
    }

    [Fact]
    public void GenerateOneFlowIdWhenTheHeaderIsMissing()
    {
        var httpContext = new DefaultHttpContext();

        var flowId = Identifiers.FlowId(httpContext);

        Guid.TryParseExact(flowId, "N", out _).ShouldBeTrue();
        Identifiers.FlowId(httpContext).ShouldBe(flowId);
    }
}
