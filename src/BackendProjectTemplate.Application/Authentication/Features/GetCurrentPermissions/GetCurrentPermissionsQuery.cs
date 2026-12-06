namespace BackendProjectTemplate.Application.Authentication.Features.GetCurrentPermissions;

/// <param name="AppUserId">The authenticated caller's Identity user id (the access token subject), never a stakeholder id.</param>
public sealed record GetCurrentPermissionsQuery(Guid AppUserId);
