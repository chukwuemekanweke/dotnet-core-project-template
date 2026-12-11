namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>An issued document's id and public number. Absent (null) until the document has actually been issued.</summary>
public sealed record FinancialDocumentReferenceResponse(Guid Id, string Number);
