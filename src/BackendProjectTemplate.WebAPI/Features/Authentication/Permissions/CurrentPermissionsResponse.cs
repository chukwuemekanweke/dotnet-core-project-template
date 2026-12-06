namespace BackendProjectTemplate.WebAPI.Features.Authentication.Permissions;

/// <summary>
/// The caller's current administrative authorization. Arrays are never null, contain no duplicates and are
/// ordinally sorted. An ordinary customer receives <c>false</c> with empty arrays.
/// </summary>
/// <param name="IsAdminPortalEligible">Whether the caller holds any administrative role.</param>
/// <param name="Roles">The caller's administrative roles; non-administrative roles are never listed.</param>
/// <param name="Permissions">The effective permission union of <paramref name="Roles"/>.</param>
public sealed record CurrentPermissionsResponse(
    bool IsAdminPortalEligible,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);
