namespace BackendProjectTemplate.Application.FinancialDocuments.Sources;

public enum InvoiceSourceVerificationFailure
{
    BillingAccountNotFound = 1,
    CurrencyNotFound = 2,
    CurrencyUnsupported = 3,
    SourceTypeUnsupported = 4,
    SubscriptionPurchaseNotFound = 5,
    SourcePaymentNotFound = 6,
    SourceMismatch = 7,
    SubscriptionRenewalNotFound = 8
}
