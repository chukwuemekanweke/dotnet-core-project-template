using BackendProjectTemplate.Application.Common.Pagination;

namespace BackendProjectTemplate.WebAPI.Features.Analytics;

public sealed record RegistrationUserListRequest(
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? TenantId = null,
    string? Cursor = null,
    int Limit = CursorPagination.DefaultLimit);
