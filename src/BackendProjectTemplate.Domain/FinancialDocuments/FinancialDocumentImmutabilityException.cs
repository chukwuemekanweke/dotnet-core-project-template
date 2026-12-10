namespace BackendProjectTemplate.Domain.FinancialDocuments;

public sealed class FinancialDocumentImmutabilityException(string message, Exception? innerException = null)
    : Exception(message, innerException);
