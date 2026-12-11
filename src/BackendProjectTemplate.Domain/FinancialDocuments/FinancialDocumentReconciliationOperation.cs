namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>The kind of document work reconciliation can re-request for an operation.</summary>
public enum FinancialDocumentReconciliationOperation
{
    PaymentDocuments = 1,
    RenewalInvoice = 2,
    RenewalVoid = 3
}
