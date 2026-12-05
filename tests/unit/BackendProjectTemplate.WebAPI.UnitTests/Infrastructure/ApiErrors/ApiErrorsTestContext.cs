using BackendProjectTemplate.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

internal static class ApiErrorsTestContext
{
    public static DefaultHttpContext CreateHttpContext(string traceIdentifier = "0HN-request-1")
    {
        var httpContext = new DefaultHttpContext { TraceIdentifier = traceIdentifier };
        httpContext.Response.Body = new MemoryStream();
        return httpContext;
    }

    /// <summary>
    /// Creates a request whose authentication service behaves like JWT bearer: a challenge sets 401 with a
    /// <c>WWW-Authenticate: Bearer</c> header and a forbid sets 403, both without a body.
    /// </summary>
    public static DefaultHttpContext CreateAuthorizationHttpContext()
    {
        var authenticationService = Substitute.For<IAuthenticationService>();
        authenticationService
            .ChallengeAsync(Arg.Any<HttpContext>(), Arg.Any<string?>(), Arg.Any<AuthenticationProperties?>())
            .Returns(callInfo =>
            {
                var context = callInfo.Arg<HttpContext>();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = "Bearer";
                return Task.CompletedTask;
            });
        authenticationService
            .ForbidAsync(Arg.Any<HttpContext>(), Arg.Any<string?>(), Arg.Any<AuthenticationProperties?>())
            .Returns(callInfo =>
            {
                callInfo.Arg<HttpContext>().Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            });

        var services = new ServiceCollection();
        services.AddSingleton(authenticationService);
        var httpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        httpContext.Response.Body = new MemoryStream();
        return httpContext;
    }

    public static AuthorizationPolicy CreatePolicy() =>
        new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(new ActiveSessionRequirement()).Build();

    /// <summary>Parses the problem body written to <paramref name="httpContext"/>'s response.</summary>
    public static JsonElement ReadProblem(HttpContext httpContext)
    {
        httpContext.Response.Body.Position = 0;
        using var document = JsonDocument.Parse(httpContext.Response.Body);
        return document.RootElement.Clone();
    }

    /// <summary>Starts a sampled W3C activity so <see cref="Activity.Current"/> carries a real trace id.</summary>
    public static (ActivityListener Listener, ActivitySource Source, Activity Activity) StartActivity(string name)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        ActivitySource.AddActivityListener(listener);
        var source = new ActivitySource(name);
        var activity = source.StartActivity(name) ?? throw new InvalidOperationException("Activity was not started.");
        return (listener, source, activity);
    }
}
