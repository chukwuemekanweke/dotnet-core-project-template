using BackendProjectTemplate.Domain.Common.Authorization;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Authentication.Permissions;

/// <summary>Simulates the Identity store being unreachable for every authorization lookup.</summary>
public sealed class UnavailablePermissionService : IUserPermissionService
{
    public const string FailureMessage = "Identity store unavailable: Host=db.internal;Password=not-a-secret";

    public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) =>
        throw new InvalidOperationException(FailureMessage);

    public Task<bool> HasAnyPermissionAsync(
        Guid userId,
        IReadOnlyCollection<string> permissions,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException(FailureMessage);

    public Task<EffectiveAuthorizationResult> GetEffectiveAuthorizationAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException(FailureMessage);
}
