using Asp.Versioning;
using BackendProjectTemplate.Application.Authentication.Constants;
using BackendProjectTemplate.Application.Authentication.Features.GoogleSignIn;
using BackendProjectTemplate.Application.Authentication.Features.LinkGoogleAccount;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using BackendProjectTemplate.WebAPI.Infrastructure.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BackendProjectTemplate.WebAPI.Features.Authentication.GoogleLinks;

[ApiController]
[ApiVersion("1.0")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
[Route(EndpointUrl.GoogleLinks.Route)]
public sealed class GoogleLinksController(
    LinkGoogleAccountHandler handler,
    IValidator<GoogleLinkRequest> validator,
    ICurrentActor currentActor) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting(RateLimitingPolicyNames.SignInPolicy)]
    [ProducesResponseType<GoogleSignInResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<GoogleSignInResponse>> Handle(
        [FromBody] GoogleLinkRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        var result = await handler.HandleAsync(
            new LinkGoogleAccountCommand(
                request.FlowToken,
                request.Password,
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                Request.Headers.UserAgent.ToString(),
                ActorContext.FromAnonymousActor(currentActor)),
            cancellationToken);

        return result.Status switch
        {
            LinkGoogleAccountStatus.Success => Ok(new GoogleSignInResponse(
                AuthenticationOutcomes.Authenticated,
                result.Tokens!.AccessToken.Value,
                result.Tokens.AccessToken.ExpiresAtUtc,
                result.Tokens.RefreshToken.Value,
                result.Tokens.RefreshToken.ExpiresAtUtc,
                "Bearer")),
            LinkGoogleAccountStatus.InvalidCredentials => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status401Unauthorized,
                AuthenticationErrorCodes.InvalidCredentials,
                "The supplied password is invalid.",
                "Invalid credentials"),
            LinkGoogleAccountStatus.AccountLocked => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status423Locked,
                AuthenticationErrorCodes.AccountLocked,
                result.LockedUntilUtc.HasValue
                    ? $"The account is locked until {result.LockedUntilUtc.Value:O}."
                    : "The account is currently locked.",
                "Account locked"),
            LinkGoogleAccountStatus.EmailVerificationRequired => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status403Forbidden,
                AuthenticationErrorCodes.EmailVerificationRequired,
                "Confirm the account email before signing in.",
                "Email verification required"),
            LinkGoogleAccountStatus.GoogleFlowExpired => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status410Gone,
                AuthenticationErrorCodes.GoogleFlowExpired,
                "The Google authentication flow has expired.",
                "Google flow expired"),
            LinkGoogleAccountStatus.GoogleFlowConsumed => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status409Conflict,
                AuthenticationErrorCodes.GoogleFlowConsumed,
                "The Google authentication flow has already been used.",
                "Google flow consumed"),
            LinkGoogleAccountStatus.GoogleAccountAlreadyLinked => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status409Conflict,
                AuthenticationErrorCodes.GoogleAccountAlreadyLinked,
                "The Google account is linked to another user.",
                "Google account already linked"),
            _ => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status400BadRequest,
                AuthenticationErrorCodes.GoogleFlowInvalid,
                "The Google authentication flow is invalid.",
                "Invalid Google flow")
        };
    }
}
