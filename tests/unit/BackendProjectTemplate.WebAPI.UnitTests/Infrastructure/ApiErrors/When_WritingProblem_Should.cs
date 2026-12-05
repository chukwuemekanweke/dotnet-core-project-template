using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_WritingProblem_Should
{
    [Fact]
    public async Task SetTheResponseStatusFromTheBodyAndUseProblemJson()
    {
        var httpContext = ApiErrorsTestContext.CreateHttpContext("0HN-request-5");

        await ApiProblem.WriteAsync(
            httpContext,
            ApiProblem.Create(httpContext, StatusCodes.Status429TooManyRequests, "rate_limited", "Slow down.", "Too many requests"));

        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests);
        httpContext.Response.ContentType.ShouldNotBeNull().ShouldStartWith("application/problem+json");
        var problem = ApiErrorsTestContext.ReadProblem(httpContext);
        problem.GetProperty("status").GetInt32().ShouldBe(StatusCodes.Status429TooManyRequests);
        problem.GetProperty("code").GetString().ShouldBe("rate_limited");
        problem.GetProperty("title").GetString().ShouldBe("Too many requests");
        problem.GetProperty("correlationId").GetString().ShouldBe("0HN-request-5");
        problem.GetProperty("flowId").GetString().ShouldNotBeNullOrWhiteSpace();
    }
}
