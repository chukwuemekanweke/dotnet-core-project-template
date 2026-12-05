using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests;

internal static class ProblemResultAssertions
{
    /// <summary>Asserts an explicit <c>ApiProblem</c> result with a matching HTTP and body status and code.</summary>
    public static ProblemDetails ShouldBeProblem(this IActionResult? result, int statusCode, string code)
    {
        var objectResult = result.ShouldBeOfType<ObjectResult>();
        objectResult.StatusCode.ShouldBe(statusCode);
        objectResult.ContentTypes.ShouldContain("application/problem+json");
        var problem = objectResult.Value.ShouldBeAssignableTo<ProblemDetails>()!;
        problem.Status.ShouldBe(statusCode);
        problem.Extensions["code"].ShouldBe(code);
        return problem;
    }

    /// <summary>Asserts a <c>validation_failed</c> problem and returns its field errors.</summary>
    public static ValidationProblemDetails ShouldBeValidationProblem(this IActionResult? result) =>
        result.ShouldBeProblem(400, "validation_failed").ShouldBeOfType<ValidationProblemDetails>();
}
