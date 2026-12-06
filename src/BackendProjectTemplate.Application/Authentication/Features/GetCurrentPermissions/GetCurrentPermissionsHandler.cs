using BackendProjectTemplate.Domain.Common.Authorization;

namespace BackendProjectTemplate.Application.Authentication.Features.GetCurrentPermissions;

/// <summary>
/// Returns the caller's current administrative roles and effective permissions. Admin Portal eligibility is
/// membership in any catalogued administrative role. Account unavailability is reported separately from a
/// customer with no administrative roles, and dependency failures propagate rather than yielding an empty result.
/// </summary>
public sealed class GetCurrentPermissionsHandler(IUserPermissionService permissionService)
{
    public async Task<GetCurrentPermissionsResult> HandleAsync(
        GetCurrentPermissionsQuery query,
        CancellationToken cancellationToken)
    {
        var authorization = await permissionService.GetEffectiveAuthorizationAsync(query.AppUserId, cancellationToken);
        return authorization.Status == EffectiveAuthorizationStatus.Resolved
            ? new GetCurrentPermissionsResult(
                GetCurrentPermissionsStatus.Success,
                authorization.HasAdministrativeRole,
                authorization.Roles,
                authorization.Permissions)
            : GetCurrentPermissionsResult.AccountUnavailable;
    }
}
