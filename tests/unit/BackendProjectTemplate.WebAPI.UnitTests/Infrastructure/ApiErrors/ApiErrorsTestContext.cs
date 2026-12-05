using BackendProjectTemplate.Infrastructure.Authentication;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;

internal static class ApiErrorsTestContext
{
    public const string NotFoundLink = "https://tools.ietf.org/html/rfc9110#section-15.5.5";

    public static ApiProblemDetailsEnricher CreateEnricher()
    {
        var options = new ApiBehaviorOptions();
        options.ClientErrorMapping[StatusCodes.Status404NotFound] = new ClientErrorData
        {
            Link = NotFoundLink,
            Title = "Not Found"
        };

        return new ApiProblemDetailsEnricher(Options.Create(options));
    }

    public static DefaultHttpContext CreateHttpContext(string traceIdentifier = "0HN-request-1") =>
        new() { TraceIdentifier = traceIdentifier };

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
        return new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
    }

    public static AuthorizationPolicy CreatePolicy() =>
        new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(new ActiveSessionRequirement()).Build();

    public static ProblemDetails? CapturedProblem(IProblemDetailsService problemDetailsService) =>
        problemDetailsService.ReceivedCalls()
            .Select(call => call.GetArguments().OfType<ProblemDetailsContext>().SingleOrDefault())
            .LastOrDefault(context => context is not null)
            ?.ProblemDetails;
}
