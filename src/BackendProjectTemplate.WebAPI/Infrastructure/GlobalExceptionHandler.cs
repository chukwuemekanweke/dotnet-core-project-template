using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace BackendProjectTemplate.WebAPI.Infrastructure;

public sealed class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger,
    IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (httpContext.Response.HasStarted)
        {
            logger.LogWarning(
                exception,
                "Unhandled exception occurred after the response started for {Path}",
                httpContext.Request.Path);

            return false;
        }

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            // The client went away; nobody is listening for a body and this is not a server failure.
            logger.LogInformation("Request to {Path} was cancelled by the client", httpContext.Request.Path);
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;

            return true;
        }

        if (exception is BadHttpRequestException badRequest)
        {
            // Kestrel/body-reading failures (malformed framing, oversized body) are client errors, not 500s.
            logger.LogWarning(exception, "Rejected unreadable request to {Path}", httpContext.Request.Path);
            await WriteProblemAsync(
                httpContext,
                exception,
                badRequest.StatusCode,
                ApiErrorCodes.ForStatus(badRequest.StatusCode),
                "Request could not be read",
                "The request could not be read. Check the request format and try again.");

            return true;
        }

        logger.LogError(exception, "Unhandled exception while processing {Path}", httpContext.Request.Path);

        Activity.Current?.SetStatus(ActivityStatusCode.Error, exception.Message);
        Activity.Current?.AddException(exception);

        await WriteProblemAsync(
            httpContext,
            exception,
            StatusCodes.Status500InternalServerError,
            ApiErrorCodes.InternalError,
            "Request failed",
            "An unexpected error occurred while processing your request. Please try again later.");

        return true;
    }

    private async Task WriteProblemAsync(
        HttpContext httpContext,
        Exception exception,
        int statusCode,
        string code,
        string title,
        string detail)
    {
        httpContext.Response.StatusCode = statusCode;
        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail
        };
        problemDetails.Extensions[ApiProblemDetailsEnricher.CodeExtension] = code;

        // The exception travels in the context for diagnostics only; it is never serialized into the body.
        await problemDetailsService.WriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = problemDetails,
                Exception = exception
            });
    }
}
