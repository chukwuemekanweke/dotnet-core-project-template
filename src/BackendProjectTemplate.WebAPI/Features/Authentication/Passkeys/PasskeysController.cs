using Asp.Versioning;
using BackendProjectTemplate.Application.Authentication.Constants;
using BackendProjectTemplate.Application.Authentication.Features.CompletePasskeyRegistration;
using BackendProjectTemplate.Application.Authentication.Features.CompletePasskeySignIn;
using BackendProjectTemplate.Application.Authentication.Features.CreatePasskeyAuthenticationOptions;
using BackendProjectTemplate.Application.Authentication.Features.CreatePasskeyRegistrationOptions;
using BackendProjectTemplate.Application.Authentication.Features.ListPasskeys;
using BackendProjectTemplate.Application.Authentication.Features.RemovePasskey;
using BackendProjectTemplate.Application.Authentication.Features.RenamePasskey;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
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
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.Features.Authentication.Passkeys;

[ApiController]
[ApiVersion("1.0")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
[Route(EndpointUrl.Passkeys.Route)]
public sealed class PasskeysController(
    CreatePasskeyRegistrationOptionsHandler createRegistrationOptionsHandler,
    CompletePasskeyRegistrationHandler completeRegistrationHandler,
    CreatePasskeyAuthenticationOptionsHandler createAuthenticationOptionsHandler,
    CompletePasskeySignInHandler completeSignInHandler,
    ListPasskeysHandler listHandler,
    RenamePasskeyHandler renameHandler,
    RemovePasskeyHandler removeHandler,
    IValidator<CreatePasskeyRegistrationOptionsRequest> createOptionsValidator,
    IValidator<CompletePasskeyRequest> completeValidator,
    IValidator<RenamePasskeyRequest> renameValidator,
    ICurrentActor currentActor) : ControllerBase
{
    [HttpPost("registration-options")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
        Policy = AuthorizationPolicyNames.RequireActiveSession)]
    [ProducesResponseType<PasskeyOptionsResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PasskeyOptionsResponse>> CreateRegistrationOptions(
        [FromBody] CreatePasskeyRegistrationOptionsRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await createOptionsValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());

        if (!TryGetAuthenticatedIdentity(out var appUserId, out var stakeholderId, out var tenantId))
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");

        var result = await createRegistrationOptionsHandler.HandleAsync(
            new CreatePasskeyRegistrationOptionsCommand(appUserId, stakeholderId, tenantId, request.Name),
            cancellationToken);
        return result is null ? Forbid() : Ok(Map(result));
    }

    [HttpPost("registrations")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
        Policy = AuthorizationPolicyNames.RequireActiveSession)]
    [ProducesResponseType<PasskeyResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<PasskeyResponse>> CompleteRegistration(
        [FromBody] CompletePasskeyRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await completeValidator.ValidateAsync(request, cancellationToken);

        if (!validation.IsValid)
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());

        if (!TryGetAuthenticatedIdentity(out var appUserId, out var stakeholderId, out var tenantId))
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");

        var result = await completeRegistrationHandler.HandleAsync(
            new CompletePasskeyRegistrationCommand(
                appUserId, stakeholderId, tenantId, request.FlowToken, request.Credential.GetRawText(),
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                HttpContext.Request.Headers.UserAgent.ToString() ?? string.Empty),
            cancellationToken);

        return result.Status switch
        {
            PasskeyOperationStatus.Success => StatusCode(StatusCodes.Status201Created, Map(result.Passkey!)),
            PasskeyOperationStatus.ExpiredFlow => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status410Gone,
                AuthenticationErrorCodes.PasskeyFlowExpired,
                "The passkey registration flow has expired.",
                "Passkey registration expired"),
            PasskeyOperationStatus.ConsumedFlow => ApiProblem.Conflict(
                HttpContext,
                AuthenticationErrorCodes.PasskeyFlowConsumed,
                "The passkey flow or credential has already been used.",
                "Passkey conflict"),
            PasskeyOperationStatus.DuplicateCredential => ApiProblem.Conflict(
                HttpContext,
                AuthenticationErrorCodes.PasskeyAlreadyRegistered,
                "The passkey flow or credential has already been used.",
                "Passkey conflict"),
            _ => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status400BadRequest,
                AuthenticationErrorCodes.InvalidPasskeyRegistration,
                "The passkey registration could not be validated.",
                "Invalid passkey registration")
        };
    }

    [HttpPost("authentication-options")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingPolicyNames.SignInPolicy)]
    [ProducesResponseType<PasskeyOptionsResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PasskeyOptionsResponse>> CreateAuthenticationOptions(CancellationToken cancellationToken)
    {
        if (!currentActor.TenantId.HasValue || currentActor.TenantId.Value == Guid.Empty)
            return ApiProblem.BadRequest(
                HttpContext,
                ApiErrorCodes.TenantHeaderRequired,
                "A valid X-Tenant-Id header is required.",
                "Missing tenant identifier");

        var result = await createAuthenticationOptionsHandler.HandleAsync(
            new CreatePasskeyAuthenticationOptionsCommand(currentActor.TenantId.Value), cancellationToken);

        return Ok(Map(result));
    }

    [HttpPost("authentication-completions")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingPolicyNames.SignInPolicy)]
    [ProducesResponseType<PasskeySignInResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PasskeySignInResponse>> CompleteAuthentication(
        [FromBody] CompletePasskeyRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await completeValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        if (!currentActor.TenantId.HasValue || currentActor.TenantId.Value == Guid.Empty)
            return ApiProblem.BadRequest(
                HttpContext,
                ApiErrorCodes.TenantHeaderRequired,
                "A valid X-Tenant-Id header is required.",
                "Missing tenant identifier");
        var result = await completeSignInHandler.HandleAsync(new CompletePasskeySignInCommand(
            currentActor.TenantId.Value,
            request.FlowToken,
            request.Credential.GetRawText(),
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
            Request.Headers.UserAgent.ToString(),
            ActorContext.FromAnonymousActor(currentActor)), cancellationToken);
        return result.Status switch
        {
            CompletePasskeySignInStatus.Success => Ok(new PasskeySignInResponse(
                AuthenticationOutcomes.Authenticated,
                result.Tokens!.AccessToken.Value,
                result.Tokens.AccessToken.ExpiresAtUtc,
                result.Tokens.RefreshToken.Value,
                result.Tokens.RefreshToken.ExpiresAtUtc,
                "Bearer")),
            CompletePasskeySignInStatus.RequiresTwoFactor => Ok(new PasskeySignInResponse(
                AuthenticationOutcomes.TwoFactorRequired,
                Challenge: result.Challenge!.Token,
                ChallengeExpiresAtUtc: result.Challenge.ExpiresAtUtc)),
            CompletePasskeySignInStatus.ExpiredFlow => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status410Gone,
                AuthenticationErrorCodes.PasskeyFlowExpired,
                "The passkey sign-in flow has expired.",
                "Passkey sign-in expired"),
            CompletePasskeySignInStatus.ConsumedFlow => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status409Conflict,
                AuthenticationErrorCodes.PasskeyFlowConsumed,
                "The passkey sign-in flow has already been used.",
                "Passkey sign-in consumed"),
            CompletePasskeySignInStatus.AccountLocked => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status423Locked,
                AuthenticationErrorCodes.AccountLocked,
                "The account is currently locked.",
                "Account locked"),
            CompletePasskeySignInStatus.EmailNotVerified => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status403Forbidden,
                AuthenticationErrorCodes.EmailVerificationRequired,
                "The account email must be verified before signing in.",
                "Email verification required"),
            CompletePasskeySignInStatus.TenantMismatch => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status403Forbidden,
                AuthenticationErrorCodes.PasskeyTenantMismatch,
                "The passkey does not belong to this tenant.",
                "Tenant mismatch"),
            _ => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status401Unauthorized,
                AuthenticationErrorCodes.InvalidPasskey,
                "The passkey assertion is invalid.",
                "Invalid passkey")
        };
    }

    [HttpGet]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
        Policy = AuthorizationPolicyNames.RequireActiveSession)]
    [ProducesResponseType<IReadOnlyList<PasskeyResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PasskeyResponse>>> List(CancellationToken cancellationToken)
    {
        if (!TryGetAuthenticatedIdentity(out var appUserId, out var stakeholderId, out var tenantId))
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");
        var result = await listHandler.HandleAsync(
            new ListPasskeysQuery(appUserId, stakeholderId, tenantId), cancellationToken);
        return result is null ? Forbid() : Ok(result.Select(Map).ToArray());
    }

    [HttpPatch("{credentialId}")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
        Policy = AuthorizationPolicyNames.RequireActiveSession)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Rename(
        string credentialId,
        [FromBody] RenamePasskeyRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await renameValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        if (!TryGetAuthenticatedIdentity(out var appUserId, out var stakeholderId, out var tenantId))
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");
        var result = await renameHandler.HandleAsync(
            new RenamePasskeyCommand(appUserId, stakeholderId, tenantId, credentialId, request.Name),
            cancellationToken);
        return result switch
        {
            PasskeyOperationStatus.Success => NoContent(),
            PasskeyOperationStatus.NotFound =>
                ApiProblem.NotFound(HttpContext, AuthenticationErrorCodes.PasskeyNotFound, "The passkey was not found."),
            _ => ApiProblem.InternalServerError(
                HttpContext,
                ApiErrorCodes.InternalError,
                title: "Unable to rename passkey")
        };
    }

    [HttpDelete("{credentialId}")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
        Policy = AuthorizationPolicyNames.RequireActiveSession)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Remove(string credentialId, CancellationToken cancellationToken)
    {
        if (!TryGetAuthenticatedIdentity(out var appUserId, out var stakeholderId, out var tenantId))
            return ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");
        var result = await removeHandler.HandleAsync(
            new RemovePasskeyCommand(
                appUserId,
                stakeholderId,
                tenantId,
                credentialId,
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                HttpContext.Request.Headers.UserAgent.ToString() ?? string.Empty),
            cancellationToken);
        return result switch
        {
            PasskeyOperationStatus.Success => NoContent(),
            PasskeyOperationStatus.NotFound =>
                ApiProblem.NotFound(HttpContext, AuthenticationErrorCodes.PasskeyNotFound, "The passkey was not found."),
            _ => ApiProblem.InternalServerError(
                HttpContext,
                ApiErrorCodes.InternalError,
                title: "Unable to remove passkey")
        };
    }

    private bool TryGetAuthenticatedIdentity(out Guid appUserId, out Guid stakeholderId, out Guid tenantId)
    {
        var appUserValue = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        var stakeholderValue = User.FindFirstValue(CustomClaimTypes.StakeholderId);
        tenantId = currentActor.TenantId ?? Guid.Empty;
        var hasAppUser = Guid.TryParse(appUserValue, out appUserId);
        var hasStakeholder = Guid.TryParse(stakeholderValue, out stakeholderId);
        return hasAppUser
            && hasStakeholder
            && tenantId != Guid.Empty;
    }

    private static PasskeyOptionsResponse Map(PasskeyOptions options) =>
        new(options.FlowToken, JsonSerializer.Deserialize<JsonElement>(options.OptionsJson), options.ExpiresAtUtc);

    private static PasskeyResponse Map(PasskeyCredential passkey) =>
        new(passkey.Id, passkey.Name, passkey.CreatedAtUtc, passkey.Transports,
            passkey.IsBackupEligible, passkey.IsBackedUp);
}
