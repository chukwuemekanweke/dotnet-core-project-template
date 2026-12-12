using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Domain.Analytics.ReadModels;

namespace BackendProjectTemplate.Application.Analytics.Features;

public sealed class ListActiveUsersHandler(IActiveUserAnalyticsReadModelRepository repository)
{
    public async Task<ListActiveUsersResult> HandleAsync(
        ActiveUserListQuery query,
        CancellationToken cancellationToken)
    {
        var (cursorLastActivityAtUtc, cursorStakeholderId) = CursorPagination.Decode(query.Cursor);
        var page = await repository.ListAsync(
            new ActiveUserReadModelListRequest(
                query.Date, query.TenantId, cursorLastActivityAtUtc, cursorStakeholderId, query.Limit),
            cancellationToken);
        var nextCursor = page.HasMore
            ? CursorPagination.Encode(page.Items[^1].LastActivityAtUtc, page.Items[^1].StakeholderId)
            : null;
        return new ListActiveUsersResult(page.Items, nextCursor);
    }
}
