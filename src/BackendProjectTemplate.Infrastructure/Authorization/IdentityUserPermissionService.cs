using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Authorization;
using Microsoft.AspNetCore.Identity;

namespace BackendProjectTemplate.Infrastructure.Authorization;

public sealed class IdentityUserPermissionService(UserManager<AppUser> userManager) : IUserPermissionService
{
    public Task<bool> HasPermissionAsync(
        Guid userId,
        string permission,
        CancellationToken cancellationToken) =>
        HasAnyPermissionAsync(userId, [permission], cancellationToken);

    public async Task<bool> HasAnyPermissionAsync(
        Guid userId,
        IReadOnlyCollection<string> permissions,
        CancellationToken cancellationToken)
    {
        var registered = permissions.Where(ApplicationPermissions.All.Contains).ToArray();
        if (registered.Length == 0)
        {
            return false;
        }

        var authorization = await GetEffectiveAuthorizationAsync(userId, cancellationToken);
        return authorization.Status == EffectiveAuthorizationStatus.Resolved &&
            registered.Any(authorization.Permissions.Contains);
    }

    public async Task<EffectiveAuthorizationResult> GetEffectiveAuthorizationAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || user.IsDeleted || user.IsAdministrativelyLocked)
        {
            return EffectiveAuthorizationResult.AccountUnavailable;
        }

        var roles = await userManager.GetRolesAsync(user);
        cancellationToken.ThrowIfCancellationRequested();

        // Only catalogued administrative roles count; unknown or customer roles grant nothing and are not reported.
        var administrativeRoles = roles.Where(ApplicationRoles.All.Contains).ToArray();
        return EffectiveAuthorizationResult.Resolved(
            administrativeRoles,
            RolePermissionMappings.ForRoles(administrativeRoles));
    }
}
