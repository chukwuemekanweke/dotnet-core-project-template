using Asp.Versioning;
using BackendProjectTemplate.Application.Authentication.Features.CompletePasswordReset;
using BackendProjectTemplate.Application.Authentication.Features.RequestPasswordReset;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using BackendProjectTemplate.WebAPI.Infrastructure.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BackendProjectTemplate.WebAPI.Features.Authentication.PasswordResets;

[ApiController]
[ApiVersion("1.0")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitingPolicyNames.PasswordResetPolicy)]
[Route(EndpointUrl.PasswordResets.Route)]
public sealed class PasswordResetsController(
    RequestPasswordResetHandler handler,
    CompletePasswordResetHandler completePasswordResetHandler,
    IValidator<PasswordResetRequest> validator,
    IValidator<CompletePasswordResetRequest> completePasswordResetValidator,
    ICurrentActor currentActor) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<RequestPasswordResetResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequestPasswordResetResponse>> Handle(
        [FromBody] PasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        var validationResult = await validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validationResult.ToValidationDictionary());
        }

        var result = await handler.HandleAsync(new RequestPasswordResetCommand(request.Email, ActorContext.FromAnonymousActor(currentActor)), cancellationToken);

        return result.Status switch
        {
            RequestPasswordResetStatus.UserNotFound => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status404NotFound,
                AuthenticationErrorCodes.EmailNotFound,
                "No account could be found for the supplied email address.",
                "Email not found"),
            _ => Accepted((string?)null, new RequestPasswordResetResponse(
                "If the account is eligible, a password reset OTP will be sent shortly."))
        };
    }

    [HttpPost("completions")]
    [ProducesResponseType<CompletePasswordResetResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CompletePasswordResetResponse>> Complete(
        [FromBody] CompletePasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        var validationResult = await completePasswordResetValidator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return ApiProblem.Validation(HttpContext, validationResult.ToValidationDictionary());
        }

        var result = await completePasswordResetHandler.HandleAsync(
            new CompletePasswordResetCommand(
                request.Email,
                request.Otp,
                request.Password,
                request.ConfirmPassword,
                ActorContext.FromAnonymousActor(currentActor),
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                HttpContext.Request.Headers.UserAgent.ToString() ?? string.Empty),
            cancellationToken);

        return result.Status switch
        {
            CompletePasswordResetStatus.Success => Ok(new CompletePasswordResetResponse(
                "Password reset successful. You can now sign in with the new password.")),
            CompletePasswordResetStatus.UserNotFound => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status404NotFound,
                AuthenticationErrorCodes.EmailNotFound,
                "No account could be found for the supplied email address.",
                "Email not found"),
            CompletePasswordResetStatus.ValidationFailed => ApiProblem.Validation(
                HttpContext,
                (result.ValidationErrors ?? new Dictionary<string, string[]>())
                .ToDictionary(entry => entry.Key, entry => entry.Value)),
            _ => ApiProblem.Status(
                HttpContext,
                StatusCodes.Status400BadRequest,
                AuthenticationErrorCodes.InvalidOtp,
                "The OTP is invalid, expired, or has already been consumed.",
                "Invalid OTP")
        };
    }
}
