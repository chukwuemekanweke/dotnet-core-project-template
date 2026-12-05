using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Diagnostics;
using System.Diagnostics;

namespace BackendProjectTemplate.WebAPI.Infrastructure;

/// <summary>
/// Last-resort error boundary. Client aborts never reach this handler: ASP.NET Core's exception handler middleware
/// already turns an <see cref="OperationCanceledException"/>/<see cref="IOException"/> on an aborted request into
/// a bodiless 499 before calling <see cref="IExceptionHandler"/> implementations.
/// </summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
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

        if (exception is BadHttpRequestException badRequest)
        {
            // Kestrel/body-reading failures (malformed framing, oversized body) are client errors, not 500s.
            logger.LogWarning(exception, "Rejected unreadable request to {Path}", httpContext.Request.Path);
            await ApiProblem.WriteAsync(
                httpContext,
                ApiProblem.Create(
                    httpContext,
                    badRequest.StatusCode,
                    ApiErrorCodes.ForStatus(badRequest.StatusCode),
                    "The request could not be read. Check the request format and try again.",
                    "Request could not be read"));

            return true;
        }

        logger.LogError(exception, "Unhandled exception while processing {Path}", httpContext.Request.Path);

        Activity.Current?.SetStatus(ActivityStatusCode.Error, exception.Message);
        Activity.Current?.AddException(exception);

        // The exception is logged and recorded on the trace only; it is never serialized into the body.
        await ApiProblem.WriteAsync(
            httpContext,
            ApiProblem.Create(
                httpContext,
                StatusCodes.Status500InternalServerError,
                ApiErrorCodes.InternalError,
                "An unexpected error occurred while processing your request. Please try again later.",
                "Request failed"));

        return true;
    }
}
