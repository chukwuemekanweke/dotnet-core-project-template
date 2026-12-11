namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>Supported invoice list orderings; every ordering is completed by the invoice id as a unique tie-breaker.</summary>
public enum InvoiceSortField
{
    IssuedAt = 1,
    DueAt = 2,
    PaidAt = 3,
    Total = 4,
    Number = 5
}
