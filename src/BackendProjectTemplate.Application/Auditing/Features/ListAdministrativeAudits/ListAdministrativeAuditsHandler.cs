using BackendProjectTemplate.Application.Common.Pagination;
using BackendProjectTemplate.Domain.Auditing.ReadModels;

namespace BackendProjectTemplate.Application.Auditing.Features.ListAdministrativeAudits;

/// <summary>
/// Lists the platform-wide administrative audit journal. Access is granted by the <c>audit.read</c> permission
/// before this handler runs; the tenant filter only narrows results to records affecting that tenant.
/// </summary>
public sealed class ListAdministrativeAuditsHandler(IAdministrativeAuditReadModelRepository repository)
{
    public async Task<ListAdministrativeAuditsResult> HandleAsync(
        ListAdministrativeAuditsQuery query,
        CancellationToken cancellationToken)
    {
        var (cursorOccurredAtUtc, cursorId) = CursorPagination.Decode(query.Cursor);
        var page = await repository.ListAsync(
            new AdministrativeAuditListRequest(query.Filter, cursorOccurredAtUtc, cursorId, query.Limit),
            cancellationToken);
        var nextCursor = page.HasMore
            ? CursorPagination.Encode(page.Items[^1].OccurredAtUtc, page.Items[^1].Id)
            : null;
        return new ListAdministrativeAuditsResult(page.Items, nextCursor);
    }
}
