using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

/// <summary>
/// Builds every first-party API error. The originating code states the status, the stable <c>code</c> and the
/// safe <c>detail</c>; this class adds <c>type</c>, a default <c>title</c>, <c>traceId</c>, <c>correlationId</c>
/// and <c>flowId</c>. Nothing changes the body after it is built.
/// <list type="bullet">
/// <item>Controllers and MVC filters return the <see cref="ObjectResult"/> helpers, for example
/// <c>return ApiProblem.NotFound(HttpContext, SubscriptionErrorCodes.SubscriptionNotFound, result.Error);</c></item>
/// <item>Middleware and framework handlers call <see cref="Create"/> (or <see cref="CreateValidation"/>) and
/// <see cref="WriteAsync"/>.</item>
/// </list>
/// Never put exception messages, stack traces, tokens, credentials or provider responses in <c>detail</c>.
/// </summary>
public static class ApiProblem
{
    public const string ContentType = "application/problem+json";
    public const string CodeExtension = "code";
    public const string TraceIdExtension = "traceId";
    public const string CorrelationIdExtension = "correlationId";
    public const string FlowIdExtension = "flowId";

    public static ObjectResult BadRequest(HttpContext httpContext, string code, string? detail = null, string? title = null) =>
        Status(httpContext, StatusCodes.Status400BadRequest, code, detail, title);

    public static ObjectResult Unauthorized(HttpContext httpContext, string code, string? detail = null, string? title = null) =>
        Status(httpContext, StatusCodes.Status401Unauthorized, code, detail, title);

    public static ObjectResult Forbidden(HttpContext httpContext, string code, string? detail = null, string? title = null) =>
        Status(httpContext, StatusCodes.Status403Forbidden, code, detail, title);

    public static ObjectResult NotFound(HttpContext httpContext, string code, string? detail = null, string? title = null) =>
        Status(httpContext, StatusCodes.Status404NotFound, code, detail, title);

    public static ObjectResult Conflict(HttpContext httpContext, string code, string? detail = null, string? title = null) =>
        Status(httpContext, StatusCodes.Status409Conflict, code, detail, title);

    public static ObjectResult UnprocessableEntity(HttpContext httpContext, string code, string? detail = null, string? title = null) =>
        Status(httpContext, StatusCodes.Status422UnprocessableEntity, code, detail, title);

    public static ObjectResult TooManyRequests(HttpContext httpContext, string code, string? detail = null, string? title = null) =>
        Status(httpContext, StatusCodes.Status429TooManyRequests, code, detail, title);

    public static ObjectResult InternalServerError(HttpContext httpContext, string code, string? detail = null, string? title = null) =>
        Status(httpContext, StatusCodes.Status500InternalServerError, code, detail, title);

    public static ObjectResult ServiceUnavailable(HttpContext httpContext, string code, string? detail = null, string? title = null) =>
        Status(httpContext, StatusCodes.Status503ServiceUnavailable, code, detail, title);

    /// <summary>A 400 <c>validation_failed</c> problem whose <c>errors</c> keep the given field names and messages.</summary>
    public static ObjectResult Validation(HttpContext httpContext, IDictionary<string, string[]> errors, string? detail = null) =>
        ToResult(CreateValidation(httpContext, errors, detail));

    /// <summary>
    /// Any other error status (for example 410 Gone or 423 Locked), or a problem that carries additional
    /// documented fields in <paramref name="extensions"/> (for example <c>retryAtUtc</c>). Extensions can never
    /// replace <c>code</c>, <c>traceId</c>, <c>correlationId</c> or <c>flowId</c>.
    /// </summary>
    public static ObjectResult Status(
        HttpContext httpContext,
        int statusCode,
        string code,
        string? detail = null,
        string? title = null,
        IReadOnlyDictionary<string, object?>? extensions = null) =>
        ToResult(Create(httpContext, statusCode, code, detail, title, extensions));

    public static ProblemDetails Create(
        HttpContext httpContext,
        int statusCode,
        string code,
        string? detail = null,
        string? title = null,
        IReadOnlyDictionary<string, object?>? extensions = null)
    {
        var problemDetails = new ProblemDetails { Status = statusCode, Title = title, Detail = detail };
        foreach (var (key, value) in extensions ?? new Dictionary<string, object?>())
        {
            problemDetails.Extensions[key] = value;
        }

        Complete(httpContext, problemDetails, code);
        return problemDetails;
    }

    public static ValidationProblemDetails CreateValidation(HttpContext httpContext, IDictionary<string, string[]> errors, string? detail = null)
    {
        var problemDetails = new ValidationProblemDetails(errors) { Status = StatusCodes.Status400BadRequest, Detail = detail };
        Complete(httpContext, problemDetails, ApiErrorCodes.ValidationFailed);
        return problemDetails;
    }

    /// <summary>Writes a problem built by <see cref="Create"/> from middleware. The HTTP status is taken from the body.</summary>
    public static Task WriteAsync(HttpContext httpContext, ProblemDetails problemDetails)
    {
        httpContext.Response.StatusCode = problemDetails.Status ?? StatusCodes.Status500InternalServerError;
        return httpContext.Response.WriteAsJsonAsync(
            problemDetails,
            problemDetails.GetType(),
            options: null,
            contentType: ContentType,
            cancellationToken: httpContext.RequestAborted);
    }

    private static ObjectResult ToResult(ProblemDetails problemDetails) =>
        new(problemDetails)
        {
            StatusCode = problemDetails.Status,
            ContentTypes = { ContentType }
        };

    private static void Complete(HttpContext httpContext, ProblemDetails problemDetails, string code)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(problemDetails.Status!.Value, StatusCodes.Status400BadRequest);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        var status = problemDetails.Status.Value;

        // ASP.NET Core's RFC 9110 status links and titles; statuses without a mapping keep about:blank.
        ClientErrorData? mapping = null;
        httpContext.RequestServices?.GetService<IOptions<ApiBehaviorOptions>>()?.Value.ClientErrorMapping
            .TryGetValue(status, out mapping);
        problemDetails.Type ??= mapping?.Link;
        problemDetails.Title ??= mapping?.Title ?? ReasonPhrases.GetReasonPhrase(status);

        problemDetails.Extensions[CodeExtension] = code;
        if (RequestIdentifiers.TraceId() is { } traceId)
        {
            problemDetails.Extensions[TraceIdExtension] = traceId;
        }

        problemDetails.Extensions[CorrelationIdExtension] = RequestIdentifiers.CorrelationId(httpContext);
        problemDetails.Extensions[FlowIdExtension] = RequestIdentifiers.FlowId(httpContext);
    }
}
