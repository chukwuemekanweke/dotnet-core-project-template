using Asp.Versioning;
using BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendProjectTemplate.WebAPI.Features.Stakeholders.AdminTenants;

/// <summary>
/// Read-only tenant directory used by administrative tools to select a target tenant, for example before
/// allocating a subscription or narrowing subscription analytics. Administrators have global tenant scope: the
/// caller's own tenant never narrows the results. Access requires the active-session check plus either the
/// dedicated <c>tenants.read</c> permission or, for existing allocation callers, <c>subscriptions.allocate</c>;
/// reading the directory never grants allocation. No step-up MFA is required because nothing is changed.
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
    [Authorize(Policy = PermissionPolicyNames.TenantDirectoryRead)]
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
            return ApiProblem.Validation(HttpContext, validation.ToValidationDictionary());
        }

        return Ok(await listAdminTenantsHandler.HandleAsync(
            new ListAdminTenantsCommand(request.Search, request.Cursor, request.Limit),
            cancellationToken));
    }
}
