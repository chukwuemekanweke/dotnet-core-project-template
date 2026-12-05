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

        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || user.IsDeleted || user.IsAdministrativelyLocked)
        {
            return false;
        }

        var roles = await userManager.GetRolesAsync(user);
        cancellationToken.ThrowIfCancellationRequested();

        var granted = RolePermissionMappings.ForRoles(roles);
        return registered.Any(granted.Contains);
    }
}
