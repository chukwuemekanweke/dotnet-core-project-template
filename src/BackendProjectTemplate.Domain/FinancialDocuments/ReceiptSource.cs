namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// The business operation a receipt's verified payment collected for, derived from the persisted payment and its
/// purchase, renewal attempt or wallet funding. Receipts persist only <see cref="FinancialDocumentSourceType.PaymentTransaction"/>.
/// </summary>
public enum ReceiptSource
{
    SubscriptionPurchase = 1,
    SubscriptionRenewal = 2,
    WalletTopUp = 3
}
