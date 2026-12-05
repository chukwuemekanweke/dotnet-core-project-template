using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_CreatingValidationProblem_Should
{
    [Fact]
    public void PreserveFieldNamesAndMessages()
    {
        var errors = new Dictionary<string, string[]>
        {
            ["Email"] = ["A valid email address is required."],
            ["prices[0].amount"] = ["Amount must be positive.", "Amount is too large."]
        };

        var result = ApiProblem.Validation(ApiErrorsTestContext.CreateHttpContext(), errors);

        result.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        var problem = result.Value.ShouldBeOfType<ValidationProblemDetails>();
        problem.Status.ShouldBe(StatusCodes.Status400BadRequest);
        problem.Extensions["code"].ShouldBe(ApiErrorCodes.ValidationFailed);
        problem.Errors["Email"].ShouldBe(["A valid email address is required."]);
        problem.Errors["prices[0].amount"].ShouldBe(["Amount must be positive.", "Amount is too large."]);
    }
}
