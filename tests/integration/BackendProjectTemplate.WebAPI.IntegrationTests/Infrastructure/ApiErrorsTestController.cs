using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;

/// <summary>
/// Test-only endpoint, added as an application part only by the scenarios that need it, so unexpected-exception
/// handling is exercised through the real MVC and exception-handler pipeline. Never part of production code.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[AllowAnonymous]
[Route(Route)]
public sealed class ApiErrorsTestController : ControllerBase
{
    public const string Route = "api/v{version:apiVersion}/test-only/api-errors";
    public const string UnexpectedFailureV1 = "/api/v1/test-only/api-errors/unexpected-failure";
    public const string SensitiveDetail = "Host=db.internal;Password=super-secret-value";

    [HttpGet("unexpected-failure")]
    public IActionResult UnexpectedFailure() =>
        throw new InvalidOperationException($"Database connection failed: {SensitiveDetail}");
}
