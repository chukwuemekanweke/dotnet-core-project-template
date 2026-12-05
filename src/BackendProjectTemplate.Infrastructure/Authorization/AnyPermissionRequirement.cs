using Microsoft.AspNetCore.Authorization;

namespace BackendProjectTemplate.Infrastructure.Authorization;

/// <summary>Satisfied when the user holds at least one of <see cref="Permissions"/>.</summary>
public sealed record AnyPermissionRequirement(IReadOnlyList<string> Permissions) : IAuthorizationRequirement;
