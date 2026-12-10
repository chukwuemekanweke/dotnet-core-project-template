namespace BackendProjectTemplate.Domain.FinancialDocuments;

public sealed class FinancialDocumentImmutabilityException(string message) : Exception(message);
