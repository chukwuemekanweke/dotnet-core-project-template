namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>A tenant-scoped payment or renewal whose automatic documents are incomplete.</summary>
public sealed record FinancialDocumentReconciliationCandidate(Guid TenantId, Guid SourceId);
