using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_CreatingProblem_WithActiveTrace_Should
{
    [Fact]
    public void ExposeTheW3CTraceIdNotTheActivityId()
    {
        var (listener, source, activity) = ApiErrorsTestContext.StartActivity(nameof(When_CreatingProblem_WithActiveTrace_Should));
        using (listener)
        using (source)
        using (activity)
        {
            var problem = ApiProblem.Create(ApiErrorsTestContext.CreateHttpContext(), StatusCodes.Status404NotFound, "not_found");

            var traceId = problem.Extensions["traceId"].ShouldBeOfType<string>();
            traceId.ShouldBe(activity.TraceId.ToHexString());
            traceId.Length.ShouldBe(32);
            traceId.ShouldNotBe(activity.Id);
        }
    }
}
