namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>A non-void invoice already exists for the same commercial source.</summary>
public sealed class InvoiceSourceConflictException(string message, Exception? innerException = null)
    : Exception(message, innerException);
