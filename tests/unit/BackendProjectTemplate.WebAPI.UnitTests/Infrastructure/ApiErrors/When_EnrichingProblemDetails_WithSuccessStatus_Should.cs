using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_EnrichingProblemDetails_WithSuccessStatus_Should
{
    [Fact]
    public void LeaveTheBodyUntouched()
    {
        var enricher = ApiErrorsTestContext.CreateEnricher();
        var httpContext = ApiErrorsTestContext.CreateHttpContext();
        var problemDetails = new ProblemDetails();

        enricher.Enrich(httpContext, problemDetails, StatusCodes.Status200OK);

        problemDetails.Status.ShouldBeNull();
        problemDetails.Title.ShouldBeNull();
        problemDetails.Extensions.ShouldBeEmpty();
    }
}
