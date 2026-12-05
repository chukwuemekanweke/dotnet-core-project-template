namespace BackendProjectTemplate.Domain.Common.Authorization;

public interface IUserPermissionService
{
    Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken);

    /// <summary>
    /// Returns <see langword="true"/> when the user currently holds at least one of the registered
    /// <paramref name="permissions"/>; unknown permissions never match.
    /// </summary>
    Task<bool> HasAnyPermissionAsync(Guid userId, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken);
}
