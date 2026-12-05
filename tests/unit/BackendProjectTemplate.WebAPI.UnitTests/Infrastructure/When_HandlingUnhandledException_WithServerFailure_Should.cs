using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure;

public sealed class When_HandlingUnhandledException_WithServerFailure_Should
{
    [Fact]
    public async Task WriteAnInternalErrorProblemWithoutExceptionDetails()
    {
        var handler = new GlobalExceptionHandler(Substitute.For<ILogger<GlobalExceptionHandler>>());
        var httpContext = ApiErrorsTestContext.CreateHttpContext();
        var exception = new InvalidOperationException("Npgsql: password authentication failed for user admin");

        var handled = await handler.TryHandleAsync(httpContext, exception, CancellationToken.None);

        handled.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status500InternalServerError);
        var problem = ApiErrorsTestContext.ReadProblem(httpContext);
        problem.GetProperty("status").GetInt32().ShouldBe(StatusCodes.Status500InternalServerError);
        problem.GetProperty("code").GetString().ShouldBe("internal_error");
        problem.GetProperty("title").GetString().ShouldBe("Request failed");
        problem.GetRawText().ShouldNotContain("Npgsql");
        problem.GetRawText().ShouldNotContain(nameof(InvalidOperationException));
    }
}
