namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// Persisted origin of a financial document. Invoices accept only <see cref="SubscriptionPurchase"/> and
/// <see cref="SubscriptionRenewal"/>; receipts accept only <see cref="PaymentTransaction"/>.
/// Value 3 (formerly wallet funding) is intentionally retired and must never be reused: wallet funding is
/// documented by a receipt for the verified collection, not by an invoice.
/// </summary>
public enum FinancialDocumentSourceType
{
    SubscriptionPurchase = 1,
    PaymentTransaction = 2,
    ExternalBusinessOperation = 4,
    SubscriptionRenewal = 5
}
