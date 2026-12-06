using Asp.Versioning;
using BackendProjectTemplate.Application.Authentication.Features.GetCurrentPermissions;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace BackendProjectTemplate.WebAPI.Features.Authentication.Permissions;

/// <summary>
/// Returns the authenticated caller's own Admin Portal eligibility, administrative roles and effective
/// permissions, resolved from current Identity role membership on every request (never from token claims).
/// It supports portal admission and navigation only; every protected endpoint still authorizes itself.
/// Available to any active session, including customers; no step-up MFA is required because nothing changes.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
[Route(EndpointUrl.CurrentUserPermissions.Route)]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme,
    Policy = AuthorizationPolicyNames.RequireActiveSession)]
public sealed class CurrentPermissionsController(GetCurrentPermissionsHandler handler) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<CurrentPermissionsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<CurrentPermissionsResponse>> Get(CancellationToken cancellationToken)
    {
        // The token subject is the Identity user id; the stakeholder id is a different identifier.
        var subject = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(subject, out var appUserId))
        {
            return AuthenticationRequired();
        }

        var result = await handler.HandleAsync(new GetCurrentPermissionsQuery(appUserId), cancellationToken);
        return result.Status switch
        {
            GetCurrentPermissionsStatus.Success => Ok(new CurrentPermissionsResponse(
                result.IsAdminPortalEligible,
                result.Roles,
                result.Permissions)),
            GetCurrentPermissionsStatus.AccountUnavailable => AuthenticationRequired(),
            _ => ApiProblem.InternalServerError(
                HttpContext,
                ApiErrorCodes.InternalError,
                title: "Unable to resolve current permissions")
        };
    }

    private ObjectResult AuthenticationRequired() =>
        ApiProblem.Unauthorized(HttpContext, ApiErrorCodes.AuthenticationRequired, "Authentication is required.");
}
