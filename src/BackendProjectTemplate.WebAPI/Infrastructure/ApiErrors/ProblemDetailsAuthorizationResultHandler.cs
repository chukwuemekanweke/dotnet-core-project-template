using BackendProjectTemplate.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

/// <summary>
/// Runs the framework challenge/forbid first, so the status code and the authentication scheme's
/// <c>WWW-Authenticate</c> header stay exactly as before, then writes the problem body when the scheme left the
/// response empty.
/// </summary>
public sealed class ProblemDetailsAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _defaultHandler = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        await _defaultHandler.HandleAsync(next, context, policy, authorizeResult);

        if (authorizeResult.Succeeded || context.Response.HasStarted)
        {
            return;
        }

        if (context.Response.StatusCode == StatusCodes.Status401Unauthorized && authorizeResult.Challenged)
        {
            await ApiProblem.WriteAsync(context, CreateChallengeProblem(context));
        }
        else if (context.Response.StatusCode == StatusCodes.Status403Forbidden && authorizeResult.Forbidden)
        {
            await ApiProblem.WriteAsync(context, CreateForbiddenProblem(context, authorizeResult));
        }
    }

    private static ProblemDetails CreateChallengeProblem(HttpContext context)
    {
        // A bearer credential was sent but the scheme could not authenticate it (expired, malformed, wrong
        // signature, wrong issuer/audience). The decision uses the request header, never error text.
        var credentialSupplied = context.Request.Headers[HeaderNames.Authorization]
            .Any(value => value?.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == true);

        return credentialSupplied
            ? ApiProblem.Create(
                context,
                StatusCodes.Status401Unauthorized,
                AuthenticationErrorCodes.InvalidAccessToken,
                "The access token is invalid or has expired. Refresh the session or sign in again.",
                "Invalid access token")
            : ApiProblem.Create(
                context,
                StatusCodes.Status401Unauthorized,
                ApiErrorCodes.AuthenticationRequired,
                "A valid bearer access token is required to access this resource.",
                "Authentication required");
    }

    private static ProblemDetails CreateForbiddenProblem(
        HttpContext context,
        PolicyAuthorizationResult authorizeResult)
    {
        var sessionInactive = authorizeResult.AuthorizationFailure?.FailedRequirements
            .OfType<ActiveSessionRequirement>()
            .Any() == true;

        return sessionInactive
            ? ApiProblem.Create(
                context,
                StatusCodes.Status403Forbidden,
                AuthenticationErrorCodes.SessionInactive,
                "The session for this access token is no longer active. Sign in again.",
                "Session inactive")
            : ApiProblem.Create(
                context,
                StatusCodes.Status403Forbidden,
                ApiErrorCodes.Forbidden,
                "You do not have permission to perform this operation.",
                "Forbidden");
    }
}
