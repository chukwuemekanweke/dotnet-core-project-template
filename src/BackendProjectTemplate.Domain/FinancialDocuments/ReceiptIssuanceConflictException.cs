namespace BackendProjectTemplate.Domain.FinancialDocuments;

public sealed class ReceiptIssuanceConflictException(string message, Exception? innerException = null)
    : Exception(message, innerException);
