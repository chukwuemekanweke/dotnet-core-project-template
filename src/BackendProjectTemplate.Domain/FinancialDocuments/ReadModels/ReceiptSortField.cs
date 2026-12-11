namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>Supported receipt list orderings; every ordering is completed by the receipt id as a unique tie-breaker.</summary>
public enum ReceiptSortField
{
    IssuedAt = 1,
    PaidAt = 2,
    Amount = 3,
    Number = 4
}
