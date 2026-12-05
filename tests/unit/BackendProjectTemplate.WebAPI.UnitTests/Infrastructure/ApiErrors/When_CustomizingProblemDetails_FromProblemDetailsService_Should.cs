using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_CustomizingProblemDetails_FromProblemDetailsService_Should
{
    [Fact]
    public void ApplyTheFullContract()
    {
        var enricher = ApiErrorsTestContext.CreateEnricher();
        var httpContext = ApiErrorsTestContext.CreateHttpContext("0HN-request-9");
        httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
        var problemDetails = new ProblemDetails();

        enricher.Customize(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problemDetails });

        problemDetails.Status.ShouldBe(StatusCodes.Status404NotFound);
        problemDetails.Extensions["code"].ShouldBe(ApiErrorCodes.NotFound);
        problemDetails.Extensions["traceId"].ShouldBe("0HN-request-9");
        problemDetails.Extensions["correlationId"].ShouldBe("0HN-request-9");
    }
}
