namespace BackendProjectTemplate.Domain.Stakeholders.ReadModels;

/// <summary>
/// Read-only directory of tenants that can be targeted by administrative operations such as subscription
/// allocation. Soft-deleted tenants are never returned.
/// </summary>
public interface ITenantDirectoryReadModelRepository
{
    Task<TenantDirectoryPage> ListAsync(
        TenantDirectoryRequest request,
        CancellationToken cancellationToken);
}
