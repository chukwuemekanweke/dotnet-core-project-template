using BackendProjectTemplate.Domain.Exports;

namespace BackendProjectTemplate.WebAPI.Features.FinancialDocuments;

public sealed record FinancialDocumentExportAcceptedResponse(Guid ExportId, ExportStatus Status);
