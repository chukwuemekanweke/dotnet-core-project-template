using BackendProjectTemplate.Domain.Common.Authorization;
using System.Collections.Concurrent;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;

/// <summary>
/// Replaces role-based permission resolution with an explicit per-user grant set, so authorization tests can
/// prove that one permission works independently of the others even though every static role combines several.
/// Unknown permissions never match, mirroring the production service.
/// </summary>
public sealed class GrantedPermissionService : IUserPermissionService
{
    private readonly ConcurrentDictionary<Guid, IReadOnlySet<string>> _grants = new();

    public void Grant(Guid userId, params string[] permissions) =>
        _grants[userId] = permissions.ToHashSet(StringComparer.Ordinal);

    public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) =>
        HasAnyPermissionAsync(userId, [permission], cancellationToken);

    public Task<bool> HasAnyPermissionAsync(
        Guid userId,
        IReadOnlyCollection<string> permissions,
        CancellationToken cancellationToken) =>
        Task.FromResult(
            _grants.TryGetValue(userId, out var granted) &&
            permissions.Any(permission => ApplicationPermissions.All.Contains(permission) && granted.Contains(permission)));

    /// <summary>
    /// Explicit grants are not role memberships, so this double reports no administrative roles and only the
    /// registered permissions granted to the user.
    /// </summary>
    public Task<EffectiveAuthorizationResult> GetEffectiveAuthorizationAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(EffectiveAuthorizationResult.Resolved(
            [],
            _grants.TryGetValue(userId, out var granted) ? granted.Where(ApplicationPermissions.All.Contains) : []));
}
