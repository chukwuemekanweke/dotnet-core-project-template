using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Domain.Authentication.Administration;

namespace BackendProjectTemplate.Application.Authentication.Features.ListAdminUsers;

public sealed record ListAdminUsersQuery(
    string? Search,
    string? Role,
    bool? IsLocked,
    Guid? TenantId,
    string? Cursor,
    int Limit);

public sealed class ListAdminUsersHandler(IAdminUserReadModelRepository repository)
{
    public async Task<ListAdminUsersResult> HandleAsync(ListAdminUsersQuery query, CancellationToken cancellationToken)
    {
        var (cursorCreatedAtUtc, cursorUserId) = CursorPagination.Decode(query.Cursor);
        var page = await repository.ListAsync(
            new AdminUserListRequest(
                query.Search,
                query.Role,
                query.IsLocked,
                query.TenantId,
                cursorCreatedAtUtc,
                cursorUserId,
                query.Limit),
            cancellationToken);
        var nextCursor = page.HasMore
            ? CursorPagination.Encode(page.Items[^1].CreatedAtUtc, page.Items[^1].UserId)
            : null;
        return new ListAdminUsersResult(page.Items, nextCursor);
    }
}
