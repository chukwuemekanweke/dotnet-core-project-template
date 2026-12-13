namespace BackendProjectTemplate.Application.Exports.Features.RequestAdministrativeAuditExport;

public interface IRequestAdministrativeAuditExportHandler
{
    Task<RequestAdministrativeAuditExportResult> HandleAsync(
        RequestAdministrativeAuditExportCommand command,
        CancellationToken cancellationToken);
}
