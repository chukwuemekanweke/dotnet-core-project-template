using Asp.Versioning;
using BackendProjectTemplate.Application.Authentication.Constants;
using BackendProjectTemplate.Application.Authentication.Features.CompleteTwoFactorChallenge;
using BackendProjectTemplate.Application.Authentication.Features.GoogleSignIn;
using BackendProjectTemplate.Application.Authentication.Features.ListSessions;
using BackendProjectTemplate.Application.Authentication.Features.LogoutSession;
using BackendProjectTemplate.Application.Authentication.Features.RefreshSession;
using BackendProjectTemplate.Application.Authentication.Features.RevokeOtherSessions;
using BackendProjectTemplate.Application.Authentication.Features.RevokeSession;
using BackendProjectTemplate.Application.Authentication.Features.SignIn;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using BackendProjectTemplate.WebAPI.Infrastructure.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace BackendProjectTemplate.WebAPI.Features.Authentication.Sessions;

[ApiController]
[ApiVersion("1.0")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
[Route(EndpointUrl.Sessions.Route)]
public sealed class SessionsController(
    SignInHandler handler,
    GoogleSignInHandler googleSignInHandler,
    LogoutSessionHandler logoutSessionHandler,
    RefreshSessionHandler refreshSessionHandler,
    IValidator<SignInRequest> validator,
    IValidator<GoogleSignInRequest> googleSignInValidator,
    IValidator<RefreshSessionRequest> refreshSessionValidator,
    TimeProvider timeProvider,
    ICurrentActor currentActor,
    ListSessionsHandler listSessionsHandler,
    RevokeSessionHandler revokeSessionHandler,
    RevokeOtherSessionsHandler revokeOtherSessionsHandler) : ControllerBase
{
    [HttpGet]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
        Policy = AuthorizationPolicyNames.RequireActiveSession)]
    [ProducesResponseType<IReadOnlyList<ActiveSessionResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ActiveSessionResponse>>> GetSessions(CancellationToken cancellationToken)
    {
        if (!TryGetSessionIdentity(out var stakeholderId, out var currentSessionId))
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");

        var sessions = await listSessionsHandler.HandleAsync(
            new ListSessionsQuery(stakeholderId, currentSessionId), cancellationToken);
        var result = sessions.Select(session => new ActiveSessionResponse(session.SessionId,
            session.DeviceName, session.DevicePlatform, session.BrowserName, session.UserAgent,
            session.FirstIpAddress, session.LastIpAddress, session.CreatedAtUtc,
            session.LastActiveAtUtc, session.ExpiresAtUtc, session.IsCurrent,
            session.City, session.State, session.Country)).ToArray();
        return Ok(result);
    }

    [HttpDelete("others")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
        Policy = AuthorizationPolicyNames.RequireActiveSession)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteOtherSessions(CancellationToken cancellationToken)
    {
        if (!TryGetSessionIdentity(out var stakeholderId, out var currentSessionId))
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");

        await revokeOtherSessionsHandler.HandleAsync(
            new RevokeOtherSessionsCommand(currentSessionId, stakeholderId), cancellationToken);
        return NoContent();
    }

    [HttpDelete("{sessionId:guid}")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
        Policy = AuthorizationPolicyNames.RequireActiveSession)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteSession(Guid sessionId, CancellationToken cancellationToken)
    {
        if (!TryGetSessionIdentity(out var stakeholderId, out _))
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");

        var revoked = await revokeSessionHandler.HandleAsync(
            new RevokeSessionCommand(sessionId, stakeholderId), cancellationToken);
        if (!revoked)
            return ApiProblem.NotFound(HttpContext, AuthenticationErrorCodes.SessionNotFound, "The session was not found.");

        return NoContent();
    }

    [HttpPost]
    [EnableRateLimiting(RateLimitingPolicyNames.SignInPolicy)]
    [ProducesResponseType<SignInResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status423Locked)]
    public async Task<ActionResult<SignInResponse>> Handle(
        [FromBody] SignInRequest request,
        CancellationToken cancellationToken)
    {
        var validationResult = await validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validationResult.ToValidationDictionary());
        }

        var command = new SignInCommand(
            request.Email,
            request.Password,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
            Request.Headers.UserAgent.ToString(),
            ActorContext.FromAnonymousActor(currentActor));

        var result = await handler.HandleAsync(command, cancellationToken);

        return result.Status switch
        {
            SignInStatus.Success => Ok(new SignInResponse(
                AuthenticationOutcomes.Authenticated,
                result.Tokens!.AccessToken.Value,
                result.Tokens.AccessToken.ExpiresAtUtc,
                result.Tokens.RefreshToken.Value,
                result.Tokens.RefreshToken.ExpiresAtUtc,
                "Bearer")),
            SignInStatus.RequiresTwoFactor => Ok(new SignInResponse(
                AuthenticationOutcomes.TwoFactorRequired,
                Challenge: result.Challenge!.Token,
                ChallengeExpiresAtUtc: result.Challenge.ExpiresAtUtc)),
            SignInStatus.EmailNotVerified => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status403Forbidden,
                AuthenticationErrorCodes.EmailVerificationRequired,
                "Verify the sign-up OTP before attempting to sign in.",
                "Email not verified"),
            SignInStatus.AccountLocked => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status423Locked,
                AuthenticationErrorCodes.AccountLocked,
                result.LockedUntilUtc.HasValue
                    ? $"The account is locked until {DateTimeFormatter.FormatHumanReadableUtc(result.LockedUntilUtc.Value, timeProvider.GetUtcNow())}."
                    : "The account is currently locked.",
                "Account locked"),
            _ => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status401Unauthorized,
                AuthenticationErrorCodes.InvalidCredentials,
                "The supplied email or password is invalid.",
                "Invalid credentials")
        };
    }

    [HttpPost("google")]
    [EnableRateLimiting(RateLimitingPolicyNames.SignInPolicy)]
    [ProducesResponseType<GoogleSignInResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status423Locked)]
    public async Task<ActionResult<GoogleSignInResponse>> HandleGoogle(
        [FromBody] GoogleSignInRequest request,
        CancellationToken cancellationToken)
    {
        var validationResult = await googleSignInValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validationResult.ToValidationDictionary());
        }

        var result = await googleSignInHandler.HandleAsync(
            new GoogleSignInCommand(
                request.IdToken,
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                Request.Headers.UserAgent.ToString(),
                ActorContext.FromAnonymousActor(currentActor),
                request.FlowToken),
            cancellationToken);

        return result.Status switch
        {
            GoogleSignInStatus.Success => Ok(new GoogleSignInResponse(
                AuthenticationOutcomes.Authenticated,
                result.Tokens!.AccessToken.Value,
                result.Tokens.AccessToken.ExpiresAtUtc,
                result.Tokens.RefreshToken.Value,
                result.Tokens.RefreshToken.ExpiresAtUtc,
                "Bearer")),
            GoogleSignInStatus.RequiresTwoFactor => Ok(new GoogleSignInResponse(
                AuthenticationOutcomes.TwoFactorRequired,
                Challenge: result.Challenge!.Token,
                ChallengeExpiresAtUtc: result.Challenge.ExpiresAtUtc)),
            GoogleSignInStatus.LinkRequired => Ok(new GoogleSignInResponse(AuthenticationOutcomes.LinkRequired)),
            GoogleSignInStatus.RegistrationRequired => Ok(new GoogleSignInResponse(AuthenticationOutcomes.RegistrationRequired)),
            GoogleSignInStatus.InvalidGoogleCredential => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status401Unauthorized,
                AuthenticationErrorCodes.InvalidGoogleCredential,
                "The supplied Google identity token is invalid or expired.",
                "Invalid Google credential"),
            GoogleSignInStatus.GoogleFlowInvalid => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status400BadRequest,
                AuthenticationErrorCodes.GoogleFlowInvalid,
                "The Google authentication flow is invalid.",
                "Invalid Google flow"),
            GoogleSignInStatus.GoogleFlowExpired => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status410Gone,
                AuthenticationErrorCodes.GoogleFlowExpired,
                "The Google authentication flow has expired.",
                "Google flow expired"),
            GoogleSignInStatus.GoogleFlowConsumed => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status409Conflict,
                AuthenticationErrorCodes.GoogleFlowConsumed,
                "The Google authentication flow has already been used.",
                "Google flow consumed"),
            GoogleSignInStatus.EmailVerificationRequired => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status403Forbidden,
                AuthenticationErrorCodes.EmailVerificationRequired,
                "The linked account email must be verified before signing in.",
                "Email verification required"),
            GoogleSignInStatus.AccountLocked => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status423Locked,
                AuthenticationErrorCodes.AccountLocked,
                result.LockedUntilUtc.HasValue
                    ? $"The account is locked until {DateTimeFormatter.FormatHumanReadableUtc(result.LockedUntilUtc.Value, timeProvider.GetUtcNow())}."
                    : "The account is currently locked.",
                "Account locked"),
            _ => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status401Unauthorized,
                AuthenticationErrorCodes.InvalidGoogleCredential,
                "The Google sign-in request could not be completed.",
                "Google sign-in failed")
        };
    }

    [HttpPost("two-factor")]
    [EnableRateLimiting(RateLimitingPolicyNames.TwoFactorVerificationPolicy)]
    [ProducesResponseType<CompleteTwoFactorChallengeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    [ProducesResponseType(StatusCodes.Status423Locked)]
    public async Task<ActionResult<CompleteTwoFactorChallengeResponse>> CompleteTwoFactor(
        [FromBody] CompleteTwoFactorChallengeRequest request,
        [FromServices] CompleteTwoFactorChallengeHandler twoFactorHandler,
        [FromServices] IValidator<CompleteTwoFactorChallengeRequest> twoFactorValidator,
        CancellationToken cancellationToken)
    {
        var validation = await twoFactorValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());

        var method = request.VerificationMethod == "authenticator"
            ? TwoFactorVerificationMethod.Authenticator
            : TwoFactorVerificationMethod.RecoveryCode;
        var result = await twoFactorHandler.HandleAsync(
            new CompleteTwoFactorChallengeCommand(request.Challenge, method, request.Code),
            cancellationToken);

        return result.Status switch
        {
            CompleteTwoFactorChallengeStatus.Success => Ok(new CompleteTwoFactorChallengeResponse(
                AuthenticationOutcomes.Authenticated,
                result.Tokens!.AccessToken.Value,
                result.Tokens.AccessToken.ExpiresAtUtc,
                result.Tokens.RefreshToken.Value,
                result.Tokens.RefreshToken.ExpiresAtUtc,
                "Bearer")),
            CompleteTwoFactorChallengeStatus.InvalidCode => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status401Unauthorized,
                AuthenticationErrorCodes.InvalidTwoFactorCode,
                "The supplied two-factor code is invalid.",
                "Invalid two-factor code"),
            CompleteTwoFactorChallengeStatus.ExpiredChallenge => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status410Gone,
                AuthenticationErrorCodes.TwoFactorChallengeExpired,
                "The two-factor challenge has expired.",
                "Two-factor challenge expired"),
            CompleteTwoFactorChallengeStatus.ConsumedChallenge => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status409Conflict,
                AuthenticationErrorCodes.TwoFactorChallengeConsumed,
                "The two-factor challenge has already been used.",
                "Two-factor challenge consumed"),
            CompleteTwoFactorChallengeStatus.ExhaustedChallenge => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status410Gone,
                AuthenticationErrorCodes.TwoFactorChallengeExhausted,
                "The two-factor challenge has no attempts remaining.",
                "Two-factor challenge exhausted"),
            CompleteTwoFactorChallengeStatus.AccountLocked => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status423Locked,
                AuthenticationErrorCodes.AccountLocked,
                result.LockedUntilUtc.HasValue
                    ? $"The account is locked until {DateTimeFormatter.FormatHumanReadableUtc(result.LockedUntilUtc.Value, timeProvider.GetUtcNow())}."
                    : "The account is currently locked.",
                "Account locked"),
            CompleteTwoFactorChallengeStatus.EmailNotVerified => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status403Forbidden,
                AuthenticationErrorCodes.EmailVerificationRequired,
                "The account email must be verified before signing in.",
                "Email verification required"),
            _ => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status400BadRequest,
                AuthenticationErrorCodes.TwoFactorChallengeInvalid,
                "The two-factor challenge is invalid.",
                "Invalid two-factor challenge")
        };
    }

    [HttpPost("refresh")]
    [EnableRateLimiting(RateLimitingPolicyNames.RefreshSessionPolicy)]
    [ExcludeFromUserActivity]
    [ProducesResponseType<RefreshSessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status423Locked)]
    public async Task<ActionResult<RefreshSessionResponse>> Refresh(
        [FromBody] RefreshSessionRequest request,
        CancellationToken cancellationToken)
    {
        var validationResult = await refreshSessionValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validationResult.ToValidationDictionary());
        }

        var result = await refreshSessionHandler.HandleAsync(
            new RefreshSessionCommand(
                request.RefreshToken,
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                Request.Headers.UserAgent.ToString(),
                ActorContext.FromAnonymousActor(currentActor)),
            cancellationToken);

        return result.Status switch
        {
            RefreshSessionStatus.Success => Ok(new RefreshSessionResponse(
                result.Tokens!.AccessToken.Value,
                result.Tokens.AccessToken.ExpiresAtUtc,
                result.Tokens.RefreshToken.Value,
                result.Tokens.RefreshToken.ExpiresAtUtc,
                "Bearer")),
            RefreshSessionStatus.EmailNotVerified => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status403Forbidden,
                AuthenticationErrorCodes.EmailVerificationRequired,
                "The linked account email must be verified before attempting to refresh the session.",
                "Email not verified"),
            RefreshSessionStatus.AccountLocked => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status423Locked,
                AuthenticationErrorCodes.AccountLocked,
                result.LockedUntilUtc.HasValue
                    ? $"The account is locked until {DateTimeFormatter.FormatHumanReadableUtc(result.LockedUntilUtc.Value, timeProvider.GetUtcNow())}."
                    : "The account is currently locked.",
                "Account locked"),
            _ => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status401Unauthorized,
                AuthenticationErrorCodes.InvalidRefreshToken,
                "The supplied refresh token is invalid, expired, or no longer active.",
                "Invalid refresh token")
        };
    }

    [HttpPost("logout")]
    [Authorize(
        AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
        Policy = AuthorizationPolicyNames.RequireActiveSession)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var bearerToken = ResolveBearerToken(Request);
        if (string.IsNullOrWhiteSpace(bearerToken))
        {
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");
        }

        JwtSecurityToken jwt;
        try
        {
            jwt = new JwtSecurityTokenHandler().ReadJwtToken(bearerToken);
        }
        catch (ArgumentException)
        {
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");
        }

        DateTimeOffset? expiresAtUtc = jwt.ValidTo == DateTime.MinValue
            ? null
            : new DateTimeOffset(DateTime.SpecifyKind(jwt.ValidTo, DateTimeKind.Utc));
        if (!expiresAtUtc.HasValue)
        {
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");
        }

        var tokenId = User.FindFirst(JwtRegisteredClaimNames.Jti)?.Value
            ?? jwt.Claims.FirstOrDefault(claim => claim.Type == JwtRegisteredClaimNames.Jti)?.Value;
        if (string.IsNullOrWhiteSpace(tokenId))
        {
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");
        }

        if (!TryGetSessionIdentity(out var stakeholderId, out var sessionId))
        {
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");
        }

        var result = await logoutSessionHandler.HandleAsync(
            new LogoutSessionCommand(tokenId, expiresAtUtc.Value, sessionId, stakeholderId,
                ActorContext.FromCurrentActor(currentActor)),
            cancellationToken);

        return result.Status switch
        {
            LogoutSessionStatus.Success => NoContent(),
            _ => ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.")
        };
    }

    private static string? ResolveBearerToken(HttpRequest request)
    {
        var authorizationHeader = request.Headers.Authorization.ToString();
        return authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorizationHeader["Bearer ".Length..].Trim()
            : null;
    }

    private bool TryGetSessionIdentity(out Guid stakeholderId, out Guid sessionId)
    {
        var hasStakeholder = Guid.TryParse(User.FindFirst(CustomClaimTypes.StakeholderId)?.Value, out stakeholderId);
        var hasSession = Guid.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sid)?.Value ??
            User.FindFirst(ClaimTypes.Sid)?.Value, out sessionId);
        return hasStakeholder && hasSession;
    }
}
