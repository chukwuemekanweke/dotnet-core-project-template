using BackendProjectTemplate.WebAPI.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure;

public sealed class When_HandlingUnhandledException_WithServerFailure_Should
{
    [Fact]
    public async Task WriteAnInternalErrorProblemWithoutExceptionDetails()
    {
        var problemDetailsService = Substitute.For<IProblemDetailsService>();
        var handler = new GlobalExceptionHandler(Substitute.For<ILogger<GlobalExceptionHandler>>(), problemDetailsService);
        var httpContext = new DefaultHttpContext();
        var exception = new InvalidOperationException("Npgsql: password authentication failed for user admin");

        var handled = await handler.TryHandleAsync(httpContext, exception, CancellationToken.None);

        handled.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status500InternalServerError);
        await problemDetailsService.Received(1).WriteAsync(Arg.Is<ProblemDetailsContext>(context =>
            context.ProblemDetails.Status == StatusCodes.Status500InternalServerError &&
            (string?)context.ProblemDetails.Extensions["code"] == "internal_error" &&
            context.ProblemDetails.Title == "Request failed" &&
            !context.ProblemDetails.Detail!.Contains("Npgsql")));
    }
}
