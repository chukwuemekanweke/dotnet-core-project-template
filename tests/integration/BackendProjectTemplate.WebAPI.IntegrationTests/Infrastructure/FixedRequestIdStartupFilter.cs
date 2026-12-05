using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;

/// <summary>
/// Test-only: lets a scenario choose the request id (<c>HttpContext.TraceIdentifier</c>, the API's
/// correlation id) through the <see cref="HeaderName"/> request header, so it can look up the audit rows and
/// outbox messages written by a request whose success body does not return the id. Registered only by the
/// scenarios that need it; never part of production code.
/// </summary>
internal sealed class FixedRequestIdStartupFilter : IStartupFilter
{
    public const string HeaderName = "X-Test-Request-Id";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
        app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(HeaderName, out var requestId) && !string.IsNullOrWhiteSpace(requestId))
                {
                    context.TraceIdentifier = requestId.ToString();
                }

                return nextMiddleware(context);
            });
            next(app);
        };
}
