using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_EnrichingProblemDetails_WithValidationErrors_Should
{
    [Fact]
    public void ClassifyAsValidationFailedAndKeepTheErrors()
    {
        var enricher = ApiErrorsTestContext.CreateEnricher();
        var httpContext = ApiErrorsTestContext.CreateHttpContext();
        var errors = new Dictionary<string, string[]> { ["From"] = ["From must be on or before To."] };
        var problemDetails = new ValidationProblemDetails(errors);

        enricher.Enrich(httpContext, problemDetails, StatusCodes.Status400BadRequest);

        problemDetails.Status.ShouldBe(StatusCodes.Status400BadRequest);
        problemDetails.Extensions["code"].ShouldBe(ApiErrorCodes.ValidationFailed);
        problemDetails.Errors.Keys.ShouldBe(["From"]);
        problemDetails.Errors["From"].ShouldBe(["From must be on or before To."]);
    }
}
