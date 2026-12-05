using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_ExecutingResult_WithNonProblemValue_Should
{
    [Fact]
    public void LeaveTheResultUntouched()
    {
        var filter = new ProblemDetailsResultFilter(ApiErrorsTestContext.CreateEnricher());
        var result = new UnauthorizedObjectResult("Invalid signature");
        var context = new ResultExecutingContext(
            new ActionContext(ApiErrorsTestContext.CreateHttpContext(), new RouteData(), new ActionDescriptor()),
            [],
            result,
            controller: new object());

        filter.OnResultExecuting(context);

        context.Result.ShouldBeSameAs(result);
        result.Value.ShouldBe("Invalid signature");
    }
}
