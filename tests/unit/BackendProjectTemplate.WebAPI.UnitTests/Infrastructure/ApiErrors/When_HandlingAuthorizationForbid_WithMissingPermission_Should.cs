using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Authorization;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_HandlingAuthorizationForbid_WithMissingPermission_Should
{
    [Fact]
    public async Task WriteAForbiddenProblem()
    {
        var problemDetailsService = Substitute.For<IProblemDetailsService>();
        var handler = new ProblemDetailsAuthorizationResultHandler(problemDetailsService);
        var httpContext = ApiErrorsTestContext.CreateAuthorizationHttpContext();
        var failure = AuthorizationFailure.Failed([new PermissionRequirement(ApplicationPermissions.All.First())]);

        await handler.HandleAsync(_ => Task.CompletedTask, httpContext, ApiErrorsTestContext.CreatePolicy(), PolicyAuthorizationResult.Forbid(failure));

        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        var problem = ApiErrorsTestContext.CapturedProblem(problemDetailsService);
        problem.ShouldNotBeNull();
        problem.Extensions["code"].ShouldBe(ApiErrorCodes.Forbidden);
    }
}
