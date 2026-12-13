namespace BackendProjectTemplate.Domain.Auditing.ReadModels;

public interface IAdministrativeAuditReadModelRepository
{
    Task<AdministrativeAuditListPage> ListAsync(
        AdministrativeAuditListRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AdministrativeAuditExportRow>> ListExportBatchAsync(
        AdministrativeAuditExportBatchRequest request,
        CancellationToken cancellationToken);
}
