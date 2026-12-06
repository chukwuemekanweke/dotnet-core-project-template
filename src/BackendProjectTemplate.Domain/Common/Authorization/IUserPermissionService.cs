namespace BackendProjectTemplate.Domain.Common.Authorization;

public interface IUserPermissionService
{
    Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken);

    /// <summary>
    /// Returns <see langword="true"/> when the user currently holds at least one of the registered
    /// <paramref name="permissions"/>; unknown permissions never match.
    /// </summary>
    Task<bool> HasAnyPermissionAsync(Guid userId, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken);

    /// <summary>
    /// Resolves the Identity user's current administrative roles and effective permissions from server-side
    /// role membership. Missing, deleted or administratively locked accounts return
    /// <see cref="EffectiveAuthorizationStatus.AccountUnavailable"/>; dependency failures propagate.
    /// </summary>
    Task<EffectiveAuthorizationResult> GetEffectiveAuthorizationAsync(Guid userId, CancellationToken cancellationToken);
}
