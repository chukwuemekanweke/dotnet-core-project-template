namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>An invoice changed concurrently (row-version conflict); reload authoritative state before retrying.</summary>
public sealed class FinancialDocumentConcurrencyException(string message, Exception? innerException = null)
    : Exception(message, innerException);
