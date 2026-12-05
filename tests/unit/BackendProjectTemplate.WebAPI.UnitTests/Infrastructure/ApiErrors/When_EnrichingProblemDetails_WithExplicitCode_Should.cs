using BackendProjectTemplate.WebAPI.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_EnrichingProblemDetails_WithExplicitCode_Should
{
    [Fact]
    public void PreserveTheEndpointValuesAndStayIdempotent()
    {
        var enricher = ApiErrorsTestContext.CreateEnricher();
        var httpContext = ApiErrorsTestContext.CreateHttpContext("0HN-request-7");
        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status423Locked,
            Title = "Account locked",
            Detail = "The account is temporarily locked."
        };
        problemDetails.Extensions["code"] = AuthenticationErrorCodes.AccountLocked;
        problemDetails.Extensions["lockoutEndUtc"] = "2026-12-05T10:00:00Z";
        problemDetails.Extensions["traceId"] = "existing-trace";

        enricher.Enrich(httpContext, problemDetails, StatusCodes.Status423Locked);
        enricher.Enrich(httpContext, problemDetails, StatusCodes.Status423Locked);

        problemDetails.Title.ShouldBe("Account locked");
        problemDetails.Type.ShouldBeNull();
        problemDetails.Extensions["code"].ShouldBe(AuthenticationErrorCodes.AccountLocked);
        problemDetails.Extensions["lockoutEndUtc"].ShouldBe("2026-12-05T10:00:00Z");
        problemDetails.Extensions["traceId"].ShouldBe("existing-trace");
        problemDetails.Extensions["correlationId"].ShouldBe("0HN-request-7");
        problemDetails.Extensions.Count.ShouldBe(4);
    }
}
