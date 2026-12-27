namespace BackendProjectTemplate.Domain.Exports;

public sealed record ReceiptPdfExportParameters(
    Guid DocumentId,
    Guid DocumentTenantId,
    FinancialDocumentExportAccessContext AccessContext);
