using BackendProjectTemplate.Domain.Exports;

namespace BackendProjectTemplate.Application.Exports.Features.RequestFinancialDocumentExport;

public sealed record RequestFinancialDocumentExportCommand(
    Guid IdempotencyKey,
    ExportType ExportType,
    Guid DocumentId,
    FinancialDocumentExportAccessContext AccessContext);
