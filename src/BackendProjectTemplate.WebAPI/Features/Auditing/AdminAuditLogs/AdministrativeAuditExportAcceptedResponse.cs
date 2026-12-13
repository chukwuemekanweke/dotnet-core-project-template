using BackendProjectTemplate.Domain.Exports;

namespace BackendProjectTemplate.WebAPI.Features.Auditing.AdminAuditLogs;

public sealed record AdministrativeAuditExportAcceptedResponse(Guid ExportId, ExportStatus Status);
