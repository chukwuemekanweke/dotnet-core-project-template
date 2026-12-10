namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>A verified payment already settled a different invoice, or the invoice was settled by another payment.</summary>
public sealed class InvoiceSettlementConflictException(string message, Exception? innerException = null)
    : Exception(message, innerException);
