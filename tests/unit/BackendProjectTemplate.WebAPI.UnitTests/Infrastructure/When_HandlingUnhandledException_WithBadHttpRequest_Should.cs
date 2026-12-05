using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure;

public sealed class When_HandlingUnhandledException_WithBadHttpRequest_Should
{
    [Fact]
    public async Task KeepTheClientErrorStatusAndCode()
    {
        var handler = new GlobalExceptionHandler(Substitute.For<ILogger<GlobalExceptionHandler>>());
        var httpContext = ApiErrorsTestContext.CreateHttpContext();
        var exception = new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);

        var handled = await handler.TryHandleAsync(httpContext, exception, CancellationToken.None);

        handled.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status413PayloadTooLarge);
        var problem = ApiErrorsTestContext.ReadProblem(httpContext);
        problem.GetProperty("status").GetInt32().ShouldBe(StatusCodes.Status413PayloadTooLarge);
        problem.GetProperty("code").GetString().ShouldBe("payload_too_large");
        problem.GetRawText().ShouldNotContain("Request body too large.");
    }
}
