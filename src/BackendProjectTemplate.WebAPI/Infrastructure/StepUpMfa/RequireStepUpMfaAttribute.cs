using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Mvc.Filters;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.Infrastructure.StepUpMfa;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class RequireStepUpMfaAttribute(string operation) : Attribute, IAsyncResourceFilter, IOrderedFilter
{
    public const string HeaderName = "X-Step-Up-Authorization";
    public int Order => int.MinValue + 100;

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var requestServices = context.HttpContext.RequestServices;
        var identityService = requestServices.GetRequiredService<IAuthenticationIdentityService>();
        var proofStore = requestServices.GetRequiredService<IStepUpMfaProofStore>();
        var canonicalizer = requestServices.GetRequiredService<StepUpMfaRequestCanonicalizer>();
        var telemetry = requestServices.GetRequiredService<ICustomTelemetryContext>();
        var logger = requestServices.GetRequiredService<ILogger<RequireStepUpMfaAttribute>>();
        var user = context.HttpContext.User;

        if (!TryResolveClaims(user, out var appUserId, out var stakeholderId, out var sessionId))
        {
            context.Result = ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaProofInvalid, "The step-up authorization could not be validated.", "Step-up MFA authorization invalid");
            return;
        }

        var appUser = await identityService.FindByIdAsync(appUserId);
        if (appUser is null || appUser.IsDeleted)
        {
            context.Result = ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaProofInvalid, "The step-up authorization could not be validated.", "Step-up MFA authorization invalid");
            return;
        }
        if (!await identityService.GetTwoFactorEnabledAsync(appUser))
        {
            context.Result = ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaEnrollmentRequired, "Enroll an authenticator before performing this operation.", "MFA enrollment required");
            return;
        }

        if (!context.HttpContext.Request.Headers.TryGetValue(HeaderName, out var header) || header.Count != 1)
        {
            context.Result = ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaVerificationRequired, "A fresh step-up MFA authorization is required.", "Step-up MFA verification required");
            return;
        }

        string? fingerprint;
        try
        {
            fingerprint = await canonicalizer.CreateFingerprintAsync(
                operation,
                context.HttpContext.Request,
                context.HttpContext.RequestAborted);
        }
        catch (JsonException)
        {
            context.Result = ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaProofInvalid, "The protected request could not be fingerprinted.", "Step-up MFA authorization invalid");
            return;
        }

        if (fingerprint is null)
        {
            context.Result = ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaOperationMismatch, "The proof does not match this operation.", "Step-up MFA operation mismatch");
            return;
        }

        StepUpMfaProofConsumptionStatus status;
        try
        {
            status = await proofStore.ConsumeAsync(
                header[0]!,
                new StepUpMfaProofConsumption(
                    appUserId,
                    stakeholderId,
                    sessionId,
                    await identityService.GetSecurityStampAsync(appUser),
                    operation,
                    fingerprint),
                context.HttpContext.RequestAborted);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Step-up MFA proof store failed closed for operation {Operation}", operation);
            telemetry.AddCustomEvent(Observability.EventNames.Authentication.StepUpMfaProofStoreFailed,
                AdditionalProperties(stakeholderId, sessionId, operation));
            context.Result = ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaProofInvalid, "The step-up authorization could not be validated.", "Step-up MFA authorization unavailable");
            return;
        }

        if (status != StepUpMfaProofConsumptionStatus.Consumed)
        {
            context.Result = status switch
            {
                StepUpMfaProofConsumptionStatus.Expired => ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaProofExpired, "Verify MFA again and retry.", "Step-up MFA proof expired"),
                StepUpMfaProofConsumptionStatus.AlreadyConsumed => ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaProofConsumed, "Verify MFA again and retry.", "Step-up MFA proof already consumed"),
                StepUpMfaProofConsumptionStatus.OperationMismatch or StepUpMfaProofConsumptionStatus.RequestMismatch =>
                    ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaOperationMismatch, "The proof does not match this request.", "Step-up MFA operation mismatch"),
                _ => ApiProblem.Forbidden(context.HttpContext, AuthenticationErrorCodes.MfaProofInvalid, "The step-up authorization could not be validated.", "Step-up MFA proof invalid")
            };
            return;
        }

        telemetry.AddCustomEvent(Observability.EventNames.Authentication.StepUpMfaProofConsumed,
            AdditionalProperties(stakeholderId, sessionId, operation));
        await next();
    }

    private static bool TryResolveClaims(ClaimsPrincipal principal, out Guid appUserId, out Guid stakeholderId, out Guid sessionId)
    {
        appUserId = default;
        stakeholderId = default;
        sessionId = default;
        return Guid.TryParse(principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ??
                principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out appUserId) &&
            Guid.TryParse(principal.FindFirst(CustomClaimTypes.StakeholderId)?.Value, out stakeholderId) &&
            Guid.TryParse(principal.FindFirst(JwtRegisteredClaimNames.Sid)?.Value ??
                principal.FindFirst(ClaimTypes.Sid)?.Value, out sessionId);
    }

    private static Dictionary<string, string> AdditionalProperties(Guid stakeholderId, Guid sessionId, string operation) =>
        new()
        {
            [Observability.PropertyNames.Common.StakeholderId] = stakeholderId.ToString(),
            [Observability.PropertyNames.Authentication.SessionId] = sessionId.ToString(),
            [Observability.PropertyNames.Authentication.StepUpOperation] = operation
        };
}
