using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Microsoft.EntityFrameworkCore;

namespace BackendProjectTemplate.Infrastructure.Persistence;

/// <summary>
/// Projects the tenant directory from the read context. Search, ordering and keyset paging by
/// <c>(Name, Id)</c> run in PostgreSQL; soft-deleted tenants are excluded by the global query filter, matching
/// the tenants <c>BillingAccountResolver</c> accepts for billing.
/// </summary>
public sealed class TenantDirectoryReadModelRepository(AppReadDbContext dbContext) : ITenantDirectoryReadModelRepository
{
    private const string LikeEscapeCharacter = "\\";

    public async Task<TenantDirectoryPage> ListAsync(
        TenantDirectoryRequest request,
        CancellationToken cancellationToken)
    {
        var tenants = dbContext.Tenants.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var pattern = $"%{EscapeLikePattern(request.Search.Trim())}%";
            tenants = tenants.Where(tenant => EF.Functions.ILike(tenant.Name, pattern, LikeEscapeCharacter));
        }

        if (request.CursorName is not null && request.CursorTenantId.HasValue)
        {
            var cursorName = request.CursorName;
            var cursorTenantId = request.CursorTenantId.Value;
            tenants = tenants.Where(tenant =>
                string.Compare(tenant.Name, cursorName) > 0 ||
                (tenant.Name == cursorName && tenant.Id.CompareTo(cursorTenantId) > 0));
        }

        var items = await tenants
            .OrderBy(tenant => tenant.Name)
            .ThenBy(tenant => tenant.Id)
            .Take(request.Limit + 1)
            .Select(tenant => new TenantDirectoryItemReadModel(tenant.Id, tenant.Name))
            .ToListAsync(cancellationToken);

        var hasMore = items.Count > request.Limit;
        if (hasMore)
        {
            items.RemoveAt(items.Count - 1);
        }

        return new TenantDirectoryPage(items, hasMore);
    }

    private static string EscapeLikePattern(string value) =>
        value
            .Replace(LikeEscapeCharacter, LikeEscapeCharacter + LikeEscapeCharacter, StringComparison.Ordinal)
            .Replace("%", LikeEscapeCharacter + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscapeCharacter + "_", StringComparison.Ordinal);
}
