namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>An issued document's id and public number; never built for drafts or from payment references.</summary>
public sealed record FinancialDocumentReferenceReadModel(Guid Id, string Number);
