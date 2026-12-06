namespace BackendProjectTemplate.Domain.Common.Authorization;

/// <summary>
/// A user's current administrative authorization, resolved from server-side Identity role membership.
/// <see cref="Roles"/> holds only catalogued administrative roles and <see cref="Permissions"/> their
/// deduplicated permission union; both are ordinally sorted and never null.
/// </summary>
public sealed record EffectiveAuthorizationResult(
    EffectiveAuthorizationStatus Status,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions)
{
    public static EffectiveAuthorizationResult AccountUnavailable { get; } =
        new(EffectiveAuthorizationStatus.AccountUnavailable, [], []);

    public bool HasAdministrativeRole => Status == EffectiveAuthorizationStatus.Resolved && Roles.Count > 0;

    public static EffectiveAuthorizationResult Resolved(IEnumerable<string> roles, IEnumerable<string> permissions) =>
        new(
            EffectiveAuthorizationStatus.Resolved,
            roles.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
            permissions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
}
