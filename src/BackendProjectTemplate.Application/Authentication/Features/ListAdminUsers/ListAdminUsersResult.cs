using BackendProjectTemplate.Domain.Authentication.Administration;

namespace BackendProjectTemplate.Application.Authentication.Features.ListAdminUsers;

/// <summary>A page of users and the cursor for the next page, or null on the last page.</summary>
public sealed record ListAdminUsersResult(IReadOnlyList<AdminUserListItem> Items, string? NextCursor);
