namespace BackendProjectTemplate.Application.Authentication.Features.GetCurrentPermissions;

public sealed record GetCurrentPermissionsResult(
    GetCurrentPermissionsStatus Status,
    bool IsAdminPortalEligible,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions)
{
    public static GetCurrentPermissionsResult AccountUnavailable { get; } =
        new(GetCurrentPermissionsStatus.AccountUnavailable, false, [], []);
}
