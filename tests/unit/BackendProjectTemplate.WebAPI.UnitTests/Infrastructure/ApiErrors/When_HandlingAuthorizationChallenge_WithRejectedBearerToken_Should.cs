using BackendProjectTemplate.WebAPI.Infrastructure;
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
        var handler = new ProblemDetailsAuthorizationResultHandler();
        var httpContext = ApiErrorsTestContext.CreateAuthorizationHttpContext();
        httpContext.Request.Headers.Authorization = "Bearer expired.token.value";

        await handler.HandleAsync(_ => Task.CompletedTask, httpContext, ApiErrorsTestContext.CreatePolicy(), PolicyAuthorizationResult.Challenge());

        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
        var problem = ApiErrorsTestContext.ReadProblem(httpContext);
        problem.GetProperty("code").GetString().ShouldBe(AuthenticationErrorCodes.InvalidAccessToken);
        problem.GetProperty("detail").GetString().ShouldNotBeNull().ShouldNotContain("expired.token.value");
        httpContext.Response.Headers.WWWAuthenticate.ToString().ShouldBe("Bearer");
    }
}
