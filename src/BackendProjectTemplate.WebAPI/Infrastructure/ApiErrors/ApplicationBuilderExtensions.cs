namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

public static class ApplicationBuilderExtensions
{
    /// <summary>
    /// Writes a problem body for error responses that would otherwise be empty, for example unknown routes (404),
    /// unsupported methods (405, the <c>Allow</c> header is kept) and unsupported request formats (415).
    /// ASP.NET Core status code pages only runs when the response has not started and has no body,
    /// content type or content length, so it never replaces or duplicates a body. HEAD requests and aborted
    /// requests are left untouched.
    /// </summary>
    public static IApplicationBuilder UseApiStatusCodePages(this IApplicationBuilder app) =>
        app.UseStatusCodePages(context =>
        {
            var httpContext = context.HttpContext;
            if (HttpMethods.IsHead(httpContext.Request.Method) || httpContext.RequestAborted.IsCancellationRequested)
            {
                return Task.CompletedTask;
            }

            var statusCode = httpContext.Response.StatusCode;
            return ApiProblem.WriteAsync(
                httpContext,
                ApiProblem.Create(httpContext, statusCode, ApiErrorCodes.ForStatus(statusCode)));
        });
}
