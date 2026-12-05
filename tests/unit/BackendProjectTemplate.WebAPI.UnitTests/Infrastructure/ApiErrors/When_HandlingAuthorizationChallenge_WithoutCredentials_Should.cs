using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_HandlingAuthorizationChallenge_WithoutCredentials_Should
{
    [Fact]
    public async Task KeepTheChallengeAndWriteAnAuthenticationRequiredProblem()
    {
        var problemDetailsService = Substitute.For<IProblemDetailsService>();
        var handler = new ProblemDetailsAuthorizationResultHandler(problemDetailsService);
        var httpContext = ApiErrorsTestContext.CreateAuthorizationHttpContext();

        await handler.HandleAsync(_ => Task.CompletedTask, httpContext, ApiErrorsTestContext.CreatePolicy(), PolicyAuthorizationResult.Challenge());

        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
        httpContext.Response.Headers.WWWAuthenticate.ToString().ShouldBe("Bearer");
        var problem = ApiErrorsTestContext.CapturedProblem(problemDetailsService);
        problem.ShouldNotBeNull();
        problem.Status.ShouldBe(StatusCodes.Status401Unauthorized);
        problem.Extensions["code"].ShouldBe(ApiErrorCodes.AuthenticationRequired);
    }
}
