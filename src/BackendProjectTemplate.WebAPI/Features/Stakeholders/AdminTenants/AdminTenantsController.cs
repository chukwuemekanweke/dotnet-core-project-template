using Asp.Versioning;
using BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.Stakeholders.AdminTenants;

/// <summary>
/// Read-only tenant directory used by administrative tools to select a target tenant, for example before
/// allocating a subscription. Administrators have global tenant scope: the caller's own tenant never narrows
/// the results. Access reuses the <c>subscriptions.allocate</c> permission and the active-session check; no
/// step-up MFA is required because nothing is changed.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route(EndpointUrl.AdminTenants.Route)]
public sealed class AdminTenantsController(
    ListAdminTenantsValidator listAdminTenantsValidator,
    ListAdminTenantsHandler listAdminTenantsHandler) : ControllerBase
{
    /// <summary>
    /// Lists non-deleted tenants ordered by name then id, optionally filtered by a case-insensitive name
    /// fragment, using an opaque <c>nextCursor</c> for continuation.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicyNames.SubscriptionsAllocate)]
    [ProducesResponseType<ListAdminTenantsResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ListAdminTenantsResult>> List(
        [FromQuery] ListAdminTenantsRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await listAdminTenantsValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return BadRequest(new ValidationProblemDetails(validation.ToValidationDictionary()));
        }

        return Ok(await listAdminTenantsHandler.HandleAsync(
            new ListAdminTenantsCommand(request.Search, request.Cursor, request.Limit),
            cancellationToken));
    }
}
