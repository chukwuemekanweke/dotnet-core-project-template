using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

/// <summary>
/// Enriches problem bodies that MVC serializes directly through output formatters, such as
/// <c>BadRequest(new ValidationProblemDetails(...))</c>, <c>Conflict(new ProblemDetails { ... })</c>, or
/// <see cref="AuthenticationProblemDetails"/> results. Those paths bypass
/// <see cref="ProblemDetailsOptions.CustomizeProblemDetails"/>. Runs for results produced by resource filters
/// too (for example step-up MFA rejections). Results whose value is not a <see cref="ProblemDetails"/> are
/// left untouched.
/// </summary>
public sealed class ProblemDetailsResultFilter(ApiProblemDetailsEnricher enricher) : IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is ObjectResult { Value: ProblemDetails problemDetails } objectResult)
        {
            enricher.Enrich(context.HttpContext, problemDetails, objectResult.StatusCode);
        }
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
