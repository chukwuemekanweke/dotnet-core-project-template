using BackendProjectTemplate.Domain.Exports;

namespace BackendProjectTemplate.Application.Exports.Features.RequestFinancialDocumentExport;

public sealed record RequestFinancialDocumentExportResult(
    RequestFinancialDocumentExportStatus RequestStatus,
    Guid? ExportId,
    ExportStatus? Status);
