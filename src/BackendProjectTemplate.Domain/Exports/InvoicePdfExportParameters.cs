namespace BackendProjectTemplate.Domain.Exports;

public sealed record InvoicePdfExportParameters(
    Guid DocumentId,
    Guid DocumentTenantId,
    FinancialDocumentExportAccessContext AccessContext);
