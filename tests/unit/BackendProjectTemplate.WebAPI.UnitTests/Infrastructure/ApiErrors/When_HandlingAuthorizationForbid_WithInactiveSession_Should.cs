using BackendProjectTemplate.Infrastructure.Authentication;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_HandlingAuthorizationForbid_WithInactiveSession_Should
{
    [Fact]
    public async Task KeepForbiddenAndWriteASessionInactiveProblem()
    {
        var problemDetailsService = Substitute.For<IProblemDetailsService>();
        var handler = new ProblemDetailsAuthorizationResultHandler(problemDetailsService);
        var httpContext = ApiErrorsTestContext.CreateAuthorizationHttpContext();
        var failure = AuthorizationFailure.Failed([new ActiveSessionRequirement()]);

        await handler.HandleAsync(_ => Task.CompletedTask, httpContext, ApiErrorsTestContext.CreatePolicy(), PolicyAuthorizationResult.Forbid(failure));

        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        var problem = ApiErrorsTestContext.CapturedProblem(problemDetailsService);
        problem.ShouldNotBeNull();
        problem.Status.ShouldBe(StatusCodes.Status403Forbidden);
        problem.Extensions["code"].ShouldBe(ApiErrorCodes.SessionInactive);
    }
}
