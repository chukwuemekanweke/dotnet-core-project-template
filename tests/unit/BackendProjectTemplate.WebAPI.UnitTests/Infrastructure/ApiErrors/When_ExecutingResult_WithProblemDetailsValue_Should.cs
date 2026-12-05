using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_ExecutingResult_WithProblemDetailsValue_Should
{
    [Fact]
    public void EnrichTheDirectlySerializedProblem()
    {
        var filter = new ProblemDetailsResultFilter(ApiErrorsTestContext.CreateEnricher());
        var problemDetails = new ValidationProblemDetails(new Dictionary<string, string[]> { ["Code"] = ["Code is required."] });
        var result = new BadRequestObjectResult(problemDetails);
        var context = new ResultExecutingContext(
            new ActionContext(ApiErrorsTestContext.CreateHttpContext(), new RouteData(), new ActionDescriptor()),
            [],
            result,
            controller: new object());

        filter.OnResultExecuting(context);

        problemDetails.Status.ShouldBe(StatusCodes.Status400BadRequest);
        problemDetails.Extensions["code"].ShouldBe(ApiErrorCodes.ValidationFailed);
        problemDetails.Extensions.ContainsKey("traceId").ShouldBeTrue();
        problemDetails.Errors["Code"].ShouldBe(["Code is required."]);
    }
}
