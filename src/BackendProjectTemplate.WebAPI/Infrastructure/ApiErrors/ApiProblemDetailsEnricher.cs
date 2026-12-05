using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using System.Diagnostics;

namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

/// <summary>
/// Applies the API problem contract to a <see cref="ProblemDetails"/> instance: <c>status</c>, <c>type</c>,
/// <c>title</c>, a stable <c>code</c>, <c>traceId</c> and <c>correlationId</c>. Values an endpoint already set are
/// never replaced, so explicit codes (including <see cref="AuthenticationErrorCodes"/>) and validation
/// <c>errors</c> pass through unchanged. Enrichment is idempotent.
/// </summary>
public sealed class ApiProblemDetailsEnricher(IOptions<ApiBehaviorOptions> apiBehaviorOptions)
{
    public const string CodeExtension = "code";
    public const string TraceIdExtension = "traceId";
    public const string CorrelationIdExtension = "correlationId";

    /// <summary>
    /// <see cref="ProblemDetailsOptions.CustomizeProblemDetails"/> hook. It runs in two situations:
    /// <list type="bullet">
    /// <item><see cref="IProblemDetailsService"/> writes (exception handler, middleware, rate limiter, authorization
    /// challenge/forbid). The caller has already set the error status on the response, so the full contract is
    /// applied here.</item>
    /// <item>MVC's <c>ProblemDetailsFactory</c> (<c>Problem()</c>, <c>ValidationProblem()</c>, client-error mapping,
    /// automatic model-state responses) while the action is still running and the response status is not yet set.
    /// Only the RFC defaults are applied there: <c>ControllerBase.Problem(extensions: ...)</c> adds its extensions
    /// with <c>Add</c> after the factory returns, so adding <c>code</c> here would collide.
    /// <see cref="ProblemDetailsResultFilter"/> completes those results before they are written.</item>
    /// </list>
    /// </summary>
    public void Customize(ProblemDetailsContext context)
    {
        if (context.HttpContext.Response.StatusCode >= StatusCodes.Status400BadRequest)
        {
            Enrich(context.HttpContext, context.ProblemDetails);
            return;
        }

        if (context.ProblemDetails.Status is { } status)
        {
            ApplyDefaults(context.ProblemDetails, status);
        }
    }

    public void Enrich(HttpContext httpContext, ProblemDetails problemDetails, int? statusCode = null)
    {
        var status = statusCode ?? problemDetails.Status ?? httpContext.Response.StatusCode;
        if (status < StatusCodes.Status400BadRequest)
        {
            return;
        }

        ApplyDefaults(problemDetails, status);

        if (!HasValue(problemDetails, CodeExtension))
        {
            var hasValidationErrors = problemDetails is HttpValidationProblemDetails { Errors.Count: > 0 };
            problemDetails.Extensions[CodeExtension] = ApiErrorCodes.ForStatus(status, hasValidationErrors);
        }

        if (!HasValue(problemDetails, TraceIdExtension))
        {
            problemDetails.Extensions[TraceIdExtension] = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        }

        if (!HasValue(problemDetails, CorrelationIdExtension) && !string.IsNullOrWhiteSpace(httpContext.TraceIdentifier))
        {
            problemDetails.Extensions[CorrelationIdExtension] = httpContext.TraceIdentifier;
        }
    }

    private void ApplyDefaults(ProblemDetails problemDetails, int status)
    {
        if (status < StatusCodes.Status400BadRequest)
        {
            return;
        }

        problemDetails.Status ??= status;

        apiBehaviorOptions.Value.ClientErrorMapping.TryGetValue(status, out var mapping);
        if (string.IsNullOrWhiteSpace(problemDetails.Type) && !string.IsNullOrWhiteSpace(mapping?.Link))
        {
            problemDetails.Type = mapping.Link;
        }

        if (string.IsNullOrWhiteSpace(problemDetails.Title))
        {
            problemDetails.Title = mapping?.Title ?? ReasonPhrases.GetReasonPhrase(status);
        }
    }

    private static bool HasValue(ProblemDetails problemDetails, string extension) =>
        problemDetails.Extensions.TryGetValue(extension, out var value)
        && value is not null
        && (value is not string text || !string.IsNullOrWhiteSpace(text));
}
