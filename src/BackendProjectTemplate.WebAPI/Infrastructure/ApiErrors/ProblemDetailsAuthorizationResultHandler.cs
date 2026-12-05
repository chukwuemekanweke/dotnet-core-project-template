using BackendProjectTemplate.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;

/// <summary>
/// Delegates challenge/forbid to the framework handler, so the status code and the authentication scheme's
/// <c>WWW-Authenticate</c> header stay exactly as before, then writes a problem body when the scheme left the
/// response empty.
/// </summary>
public sealed class ProblemDetailsAuthorizationResultHandler(IProblemDetailsService problemDetailsService)
    : IAuthorizationMiddlewareResultHandler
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

        var problemDetails = context.Response.StatusCode switch
        {
            StatusCodes.Status401Unauthorized when authorizeResult.Challenged => CreateChallengeProblem(context),
            StatusCodes.Status403Forbidden when authorizeResult.Forbidden => CreateForbiddenProblem(authorizeResult),
            _ => null
        };

        if (problemDetails is null)
        {
            return;
        }

        await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problemDetails
        });
    }

    private static ProblemDetails CreateChallengeProblem(HttpContext context)
    {
        // A bearer credential was sent but the scheme could not authenticate it (expired, malformed, wrong
        // signature, wrong issuer/audience). The decision uses the request header, never error text.
        var credentialSupplied = context.Request.Headers[HeaderNames.Authorization]
            .Any(value => value?.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == true);

        return credentialSupplied
            ? Create(
                StatusCodes.Status401Unauthorized,
                ApiErrorCodes.InvalidAccessToken,
                "Invalid access token",
                "The access token is invalid or has expired. Refresh the session or sign in again.")
            : Create(
                StatusCodes.Status401Unauthorized,
                ApiErrorCodes.AuthenticationRequired,
                "Authentication required",
                "A valid bearer access token is required to access this resource.");
    }

    private static ProblemDetails CreateForbiddenProblem(PolicyAuthorizationResult authorizeResult)
    {
        var sessionInactive = authorizeResult.AuthorizationFailure?.FailedRequirements
            .OfType<ActiveSessionRequirement>()
            .Any() == true;

        return sessionInactive
            ? Create(
                StatusCodes.Status403Forbidden,
                ApiErrorCodes.SessionInactive,
                "Session inactive",
                "The session for this access token is no longer active. Sign in again.")
            : Create(
                StatusCodes.Status403Forbidden,
                ApiErrorCodes.Forbidden,
                "Forbidden",
                "You do not have permission to perform this operation.");
    }

    private static ProblemDetails Create(int status, string code, string title, string detail)
    {
        var problemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problemDetails.Extensions[ApiProblemDetailsEnricher.CodeExtension] = code;
        return problemDetails;
    }
}
