using Microsoft.AspNetCore.Http;
using Shouldly;
using Identifiers = BackendProjectTemplate.WebAPI.Infrastructure.RequestIdentifiers;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.RequestIdentifiers;

public sealed class When_ResolvingCorrelationId_Should
{
    [Fact]
    public void UseTheAspNetCoreRequestIdentifier()
    {
        var httpContext = new DefaultHttpContext { TraceIdentifier = "0HN8QG9K2P001:00000001" };

        Identifiers.CorrelationId(httpContext).ShouldBe("0HN8QG9K2P001:00000001");
    }

    [Fact]
    public void AssignOneIdentifierWhenTheRequestHasNone()
    {
        var httpContext = new DefaultHttpContext { TraceIdentifier = string.Empty };

        var correlationId = Identifiers.CorrelationId(httpContext);

        correlationId.ShouldNotBeNullOrWhiteSpace();
        httpContext.TraceIdentifier.ShouldBe(correlationId);
        Identifiers.CorrelationId(httpContext).ShouldBe(correlationId);
    }
}
