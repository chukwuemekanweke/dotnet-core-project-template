using BackendProjectTemplate.Domain.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace BackendProjectTemplate.Infrastructure.Authorization;

/// <summary>
/// Evaluates <see cref="AnyPermissionRequirement"/> against current server-side role membership with the same
/// fail-closed rules as <see cref="PermissionAuthorizationHandler"/>: every listed permission must be registered,
/// and unknown users or dependency failures deny.
/// </summary>
public sealed class AnyPermissionAuthorizationHandler(
    IUserPermissionService permissionService,
    ILogger<AnyPermissionAuthorizationHandler> logger)
    : AuthorizationHandler<AnyPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        AnyPermissionRequirement requirement)
    {
        if (requirement.Permissions.Count == 0 ||
            requirement.Permissions.Any(permission => !ApplicationPermissions.All.Contains(permission)))
        {
            logger.LogWarning(
                "Authorization denied because permission set {Permissions} contains an unregistered permission",
                string.Join(',', requirement.Permissions));
            return;
        }

        var subject = context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(subject, out var userId))
        {
            return;
        }

        try
        {
            if (await permissionService.HasAnyPermissionAsync(userId, requirement.Permissions, CancellationToken.None))
            {
                context.Succeed(requirement);
                return;
            }

            logger.LogInformation(
                "Permission authorization denied for user {UserId} and permission set {Permissions}",
                userId,
                string.Join(',', requirement.Permissions));
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Permission authorization failed closed for user {UserId} and permission set {Permissions}",
                userId,
                string.Join(',', requirement.Permissions));
        }
    }
}
