using BackendProjectTemplate.Application.Common.Pagination;

namespace BackendProjectTemplate.WebAPI.Features.Analytics;

public sealed record ActiveUserListRequest(
    DateOnly? Date = null,
    Guid? TenantId = null,
    string? Cursor = null,
    int Limit = CursorPagination.DefaultLimit);
