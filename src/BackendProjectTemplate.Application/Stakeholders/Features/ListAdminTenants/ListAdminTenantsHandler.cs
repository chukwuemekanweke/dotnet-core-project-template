using BackendProjectTemplate.Domain.Stakeholders.ReadModels;

namespace BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;

/// <summary>
/// Lists the tenants an administrator may target, for example when allocating a subscription. Administrators
/// have global tenant scope, so the acting administrator's own tenant never narrows the directory.
/// </summary>
public sealed class ListAdminTenantsHandler(ITenantDirectoryReadModelRepository readModelRepository)
{
    public async Task<ListAdminTenantsResult> HandleAsync(ListAdminTenantsCommand command, CancellationToken cancellationToken)
    {
        if (!TenantDirectoryCursor.TryDecode(command.Cursor, out var cursor))
        {
            throw new InvalidOperationException("Invalid cursor.");
        }

        var search = string.IsNullOrWhiteSpace(command.Search) ? null : command.Search.Trim();
        var page = await readModelRepository.ListAsync(
            new TenantDirectoryRequest(search, cursor?.Name, cursor?.TenantId, command.Limit),
            cancellationToken);

        var nextCursor = page.HasMore
            ? TenantDirectoryCursor.Encode(page.Items[^1].Name, page.Items[^1].Id)
            : null;
        return new ListAdminTenantsResult(
            page.Items.Select(item => new AdminTenantResponse(item.Id, item.Name)).ToArray(),
            nextCursor);
    }
}
