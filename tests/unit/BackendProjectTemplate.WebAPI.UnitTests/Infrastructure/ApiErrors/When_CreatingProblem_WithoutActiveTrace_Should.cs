using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Shouldly;
using System.Diagnostics;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_CreatingProblem_WithoutActiveTrace_Should
{
    [Fact]
    public void OmitTheTraceIdInsteadOfSubstitutingAnotherIdentifier()
    {
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            var problem = ApiProblem.Create(ApiErrorsTestContext.CreateHttpContext("0HN-request-3"), StatusCodes.Status404NotFound, "not_found");

            problem.Extensions.ShouldNotContainKey("traceId");
            problem.Extensions["correlationId"].ShouldBe("0HN-request-3");
        }
        finally
        {
            Activity.Current = previous;
        }
    }
}
