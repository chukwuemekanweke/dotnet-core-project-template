using BackendProjectTemplate.WebAPI.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure;

public sealed class When_HandlingUnhandledException_WithBadHttpRequest_Should
{
    [Fact]
    public async Task KeepTheClientErrorStatusAndCode()
    {
        var problemDetailsService = Substitute.For<IProblemDetailsService>();
        var handler = new GlobalExceptionHandler(Substitute.For<ILogger<GlobalExceptionHandler>>(), problemDetailsService);
        var httpContext = new DefaultHttpContext();
        var exception = new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);

        var handled = await handler.TryHandleAsync(httpContext, exception, CancellationToken.None);

        handled.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status413PayloadTooLarge);
        await problemDetailsService.Received(1).WriteAsync(Arg.Is<ProblemDetailsContext>(context =>
            context.ProblemDetails.Status == StatusCodes.Status413PayloadTooLarge &&
            (string?)context.ProblemDetails.Extensions["code"] == "payload_too_large"));
    }
}
