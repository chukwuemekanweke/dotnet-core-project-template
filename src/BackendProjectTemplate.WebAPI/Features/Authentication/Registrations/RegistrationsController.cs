using Asp.Versioning;
using BackendProjectTemplate.Application.Authentication.Constants;
using BackendProjectTemplate.Application.Authentication.Features.GoogleSignUp;
using BackendProjectTemplate.Application.Authentication.Features.SignUp;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using BackendProjectTemplate.WebAPI.Infrastructure.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BackendProjectTemplate.WebAPI.Features.Authentication.Registrations;

[ApiController]
[ApiVersion("1.0")]
[EnableRateLimiting(RateLimitingPolicyNames.SignUpPolicy)]
[Route(EndpointUrl.Registrations.Route)]
public sealed class RegistrationsController(
    SignUpHandler handler,
    GoogleSignUpHandler googleSignUpHandler,
    IValidator<SignUpRequest> validator,
    IValidator<GoogleSignUpRequest> googleSignUpValidator,
    ICurrentActor currentActor) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<SignUpResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SignUpResponse>> Handle(
        [FromBody] SignUpRequest request,
        CancellationToken cancellationToken)
    {
        var validationResult = await validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validationResult.ToValidationDictionary());
        }

        var command = new SignUpCommand(
            request.Email,
            request.Password,
            request.ConfirmPassword,
            request.CountryId,
            request.FirstName,
            request.LastName,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
            ActorContext.FromAnonymousActor(currentActor),
            request.Language);

        var result = await handler.HandleAsync(command, cancellationToken);

        return result.Status switch
        {
            SignUpStatus.DuplicateEmail => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status409Conflict,
                AuthenticationErrorCodes.EmailAlreadyRegistered,
                "An account with this email address already exists.",
                "Email already exists"),
            SignUpStatus.ValidationFailed => ApiProblem.Validation(
                HttpContext,
                new Dictionary<string, string[]>(result.ValidationErrors ?? new Dictionary<string, string[]>())),
            SignUpStatus.CountryMismatch => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status400BadRequest,
                AuthenticationErrorCodes.CountryMismatch,
                "The selected country does not match the country resolved from the request IP address.",
                "Country does not match request location"),
            _ => Accepted((string?)null, new SignUpResponse(
                request.Email,
                "The sign-up request has been accepted. The account verification OTP will be sent shortly.",
                result.RetryAtUtc!.Value))
        };
    }

    [HttpPost("google")]
    [ProducesResponseType<GoogleSignUpResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GoogleSignUpResponse>> HandleGoogle(
        [FromBody] GoogleSignUpRequest request,
        CancellationToken cancellationToken)
    {
        var validationResult = await googleSignUpValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validationResult.ToValidationDictionary());
        }

        var result = await googleSignUpHandler.HandleAsync(
            new GoogleSignUpCommand(
                request.FlowToken,
                request.CountryId,
                request.FirstName,
                request.LastName,
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                ActorContext.FromAnonymousActor(currentActor),
                request.Language,
                HttpContext.Request.Headers.UserAgent.ToString() ?? string.Empty),
            cancellationToken);

        return result.Status switch
        {
            GoogleSignUpStatus.DuplicateEmail => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status409Conflict,
                AuthenticationErrorCodes.EmailAlreadyRegistered,
                "An account with this email address already exists.",
                "Email already exists"),
            GoogleSignUpStatus.DuplicateGoogleAccount => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status409Conflict,
                AuthenticationErrorCodes.GoogleAccountAlreadyLinked,
                "This Google account is already linked to another user.",
                "Google account already linked"),
            GoogleSignUpStatus.ValidationFailed => ApiProblem.Validation(
                HttpContext,
                new Dictionary<string, string[]>(result.ValidationErrors ?? new Dictionary<string, string[]>())),
            GoogleSignUpStatus.CountryMismatch => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status400BadRequest,
                AuthenticationErrorCodes.CountryMismatch,
                "The selected country does not match the country resolved from the request IP address.",
                "Country does not match request location"),
            GoogleSignUpStatus.GoogleFlowInvalid => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status400BadRequest,
                AuthenticationErrorCodes.GoogleFlowInvalid,
                "The Google authentication flow is invalid.",
                "Invalid Google flow"),
            GoogleSignUpStatus.GoogleFlowExpired => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status410Gone,
                AuthenticationErrorCodes.GoogleFlowExpired,
                "The Google authentication flow has expired.",
                "Google flow expired"),
            GoogleSignUpStatus.GoogleFlowConsumed => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status409Conflict,
                AuthenticationErrorCodes.GoogleFlowConsumed,
                "The Google authentication flow has already been used.",
                "Google flow consumed"),
            GoogleSignUpStatus.EmailVerificationRequired => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status403Forbidden,
                AuthenticationErrorCodes.EmailVerificationRequired,
                "Confirm the account email before signing in.",
                "Email verification required",
                new Dictionary<string, object?>
                {
                    ["email"] = result.Email
                        ?? throw new InvalidOperationException("Email is required for the email-verification continuation."),
                    ["retryAtUtc"] = result.RetryAtUtc
                        ?? throw new InvalidOperationException("Retry time is required for the email-verification continuation.")
                }),
            _ => Ok(new GoogleSignUpResponse(
                AuthenticationOutcomes.Authenticated,
                result.Email ?? string.Empty,
                result.Tokens!.AccessToken.Value,
                result.Tokens.AccessToken.ExpiresAtUtc,
                result.Tokens.RefreshToken.Value,
                result.Tokens.RefreshToken.ExpiresAtUtc,
                "Bearer"))
        };
    }
}
