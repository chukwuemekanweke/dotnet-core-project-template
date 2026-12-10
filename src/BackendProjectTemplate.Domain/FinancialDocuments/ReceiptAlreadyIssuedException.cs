namespace BackendProjectTemplate.Domain.FinancialDocuments;

public sealed class ReceiptAlreadyIssuedException(string message, Exception innerException)
    : Exception(message, innerException);
