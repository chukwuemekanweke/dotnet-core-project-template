using BackendProjectTemplate.Domain.Common.Observability;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace BackendProjectTemplate.WebAPI.UnitTests;

internal static class CurrentActorMiddlewareTestContext
{
    public static ICustomTelemetryContext CreateTelemetryContext()
    {
        var telemetryContext = Substitute.For<ICustomTelemetryContext>();
        telemetryContext.SetProperty(Arg.Any<string>(), Arg.Any<string>()).Returns(telemetryContext);
        return telemetryContext;
    }

    /// <summary>Creates a request that routing has matched to a controller action.</summary>
    public static DefaultHttpContext CreateControllerRequest(string path)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = path;
        httpContext.Response.Body = new MemoryStream();
        httpContext.SetEndpoint(new Endpoint(
            requestDelegate: null,
            new EndpointMetadataCollection(new ControllerActionDescriptor()),
            "test"));
        return httpContext;
    }
}
