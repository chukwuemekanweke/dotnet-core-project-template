using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_CreatingProblem_WithExplicitCode_Should
{
    [Fact]
    public void ReturnAProblemResultWhoseStatusMatchesTheBody()
    {
        var httpContext = ApiErrorsTestContext.CreateHttpContext("0HN-request-7");

        var result = ApiProblem.Conflict(httpContext, "subscription_plan_code_conflict", "The plan code is already used.");

        result.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        result.ContentTypes.ShouldBe(["application/problem+json"]);
        var problem = result.Value.ShouldBeOfType<ProblemDetails>();
        problem.Status.ShouldBe(StatusCodes.Status409Conflict);
        problem.Title.ShouldBe("Conflict");
        problem.Detail.ShouldBe("The plan code is already used.");
        problem.Extensions["code"].ShouldBe("subscription_plan_code_conflict");
        problem.Extensions["correlationId"].ShouldBe("0HN-request-7");
        problem.Extensions["flowId"].ShouldBeOfType<string>().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void KeepAnExplicitTitle()
    {
        var problem = ApiProblem.Create(
            ApiErrorsTestContext.CreateHttpContext(),
            StatusCodes.Status423Locked,
            "account_locked",
            "The account is currently locked.",
            "Account locked");

        problem.Title.ShouldBe("Account locked");
        problem.Status.ShouldBe(StatusCodes.Status423Locked);
    }

    [Fact]
    public void RejectASuccessStatus()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            ApiProblem.Create(ApiErrorsTestContext.CreateHttpContext(), StatusCodes.Status200OK, "not_an_error"));
    }

    [Fact]
    public void RejectAMissingCode()
    {
        Should.Throw<ArgumentException>(() =>
            ApiProblem.NotFound(ApiErrorsTestContext.CreateHttpContext(), " "));
    }
}
