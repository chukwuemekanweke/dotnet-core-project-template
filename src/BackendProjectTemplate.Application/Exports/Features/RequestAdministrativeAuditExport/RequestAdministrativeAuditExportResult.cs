using BackendProjectTemplate.Domain.Exports;

namespace BackendProjectTemplate.Application.Exports.Features.RequestAdministrativeAuditExport;

public sealed record RequestAdministrativeAuditExportResult(
    RequestAdministrativeAuditExportStatus RequestStatus,
    Guid? ExportId,
    ExportStatus? Status);
