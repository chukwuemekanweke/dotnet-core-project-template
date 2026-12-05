using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_HandlingAuthorizationChallenge_WithRejectedBearerToken_Should
{
    [Fact]
    public async Task WriteAnInvalidAccessTokenProblem()
    {
        var problemDetailsService = Substitute.For<IProblemDetailsService>();
        var handler = new ProblemDetailsAuthorizationResultHandler(problemDetailsService);
        var httpContext = ApiErrorsTestContext.CreateAuthorizationHttpContext();
        httpContext.Request.Headers.Authorization = "Bearer expired.token.value";

        await handler.HandleAsync(_ => Task.CompletedTask, httpContext, ApiErrorsTestContext.CreatePolicy(), PolicyAuthorizationResult.Challenge());

        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
        var problem = ApiErrorsTestContext.CapturedProblem(problemDetailsService);
        problem.ShouldNotBeNull();
        problem.Extensions["code"].ShouldBe(ApiErrorCodes.InvalidAccessToken);
        problem.Detail.ShouldNotBeNull();
        problem.Detail.ShouldNotContain("expired.token.value");
    }
}
