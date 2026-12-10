namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>The database rejected a second original receipt for the same verified payment.</summary>
public sealed class ReceiptAlreadyIssuedException(string message, Exception innerException)
    : Exception(message, innerException);
