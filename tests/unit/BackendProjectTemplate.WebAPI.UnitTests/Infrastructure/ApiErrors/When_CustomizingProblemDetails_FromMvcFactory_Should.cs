using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_CustomizingProblemDetails_FromMvcFactory_Should
{
    [Fact]
    public void ApplyOnlyDefaultsSoProblemExtensionsCanStillBeAdded()
    {
        var enricher = ApiErrorsTestContext.CreateEnricher();
        var httpContext = ApiErrorsTestContext.CreateHttpContext();
        var problemDetails = new ProblemDetails { Status = StatusCodes.Status404NotFound };

        // While an action runs, the response status is still 200; ControllerBase.Problem(extensions: ...) then
        // calls Extensions.Add for each supplied extension after the factory returns.
        enricher.Customize(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problemDetails });
        problemDetails.Extensions.Add("code", ApiErrorCodes.SubscriptionPlanCodeConflict);

        problemDetails.Type.ShouldBe(ApiErrorsTestContext.NotFoundLink);
        problemDetails.Title.ShouldBe("Not Found");
        problemDetails.Extensions["code"].ShouldBe(ApiErrorCodes.SubscriptionPlanCodeConflict);
        problemDetails.Extensions.ContainsKey("correlationId").ShouldBeFalse();
    }
}
