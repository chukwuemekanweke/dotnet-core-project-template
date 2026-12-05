using BackendProjectTemplate.Infrastructure.Authentication;
using BackendProjectTemplate.WebAPI.Infrastructure;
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
        var handler = new ProblemDetailsAuthorizationResultHandler();
        var httpContext = ApiErrorsTestContext.CreateAuthorizationHttpContext();
        var failure = AuthorizationFailure.Failed([new ActiveSessionRequirement()]);

        await handler.HandleAsync(_ => Task.CompletedTask, httpContext, ApiErrorsTestContext.CreatePolicy(), PolicyAuthorizationResult.Forbid(failure));

        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        var problem = ApiErrorsTestContext.ReadProblem(httpContext);
        problem.GetProperty("status").GetInt32().ShouldBe(StatusCodes.Status403Forbidden);
        problem.GetProperty("code").GetString().ShouldBe(AuthenticationErrorCodes.SessionInactive);
    }
}
