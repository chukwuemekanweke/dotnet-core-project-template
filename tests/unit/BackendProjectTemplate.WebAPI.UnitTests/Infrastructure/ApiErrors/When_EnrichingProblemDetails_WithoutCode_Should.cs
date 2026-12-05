using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_EnrichingProblemDetails_WithoutCode_Should
{
    [Fact]
    public void AddTheGenericCodeStatusTypeTitleAndCorrelation()
    {
        var enricher = ApiErrorsTestContext.CreateEnricher();
        var httpContext = ApiErrorsTestContext.CreateHttpContext("0HN-request-42");
        var problemDetails = new ProblemDetails { Detail = "Subscription plan not found." };

        enricher.Enrich(httpContext, problemDetails, StatusCodes.Status404NotFound);

        problemDetails.Status.ShouldBe(StatusCodes.Status404NotFound);
        problemDetails.Type.ShouldBe(ApiErrorsTestContext.NotFoundLink);
        problemDetails.Title.ShouldBe("Not Found");
        problemDetails.Detail.ShouldBe("Subscription plan not found.");
        problemDetails.Extensions["code"].ShouldBe(ApiErrorCodes.NotFound);
        problemDetails.Extensions["traceId"].ShouldBe("0HN-request-42");
        problemDetails.Extensions["correlationId"].ShouldBe("0HN-request-42");
    }
}
