using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

public sealed class When_CreatingProblem_WithExtensions_Should
{
    [Fact]
    public void KeepDocumentedFieldsButNeverReplaceContractFields()
    {
        var retryAtUtc = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var httpContext = ApiErrorsTestContext.CreateHttpContext("0HN-request-9");

        var problem = ApiProblem.Create(
            httpContext,
            StatusCodes.Status423Locked,
            "account_locked",
            extensions: new Dictionary<string, object?>
            {
                ["retryAtUtc"] = retryAtUtc,
                ["code"] = "overridden",
                ["correlationId"] = "spoofed"
            });

        problem.Extensions["retryAtUtc"].ShouldBe(retryAtUtc);
        problem.Extensions["code"].ShouldBe("account_locked");
        problem.Extensions["correlationId"].ShouldBe("0HN-request-9");
    }
}
