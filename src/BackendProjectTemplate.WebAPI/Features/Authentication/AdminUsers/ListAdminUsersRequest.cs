using BackendProjectTemplate.Application.Common.Pagination;

namespace BackendProjectTemplate.WebAPI.Features.Authentication.AdminUsers;

public sealed record ListAdminUsersRequest(
    string? Search = null,
    string? Role = null,
    bool? IsLocked = null,
    Guid? TenantId = null,
    string? Cursor = null,
    int Limit = CursorPagination.DefaultLimit);
