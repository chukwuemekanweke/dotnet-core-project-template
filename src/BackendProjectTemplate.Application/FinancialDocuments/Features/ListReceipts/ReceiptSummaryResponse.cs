using BackendProjectTemplate.Application.FinancialDocuments.Reading;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListReceipts;

/// <summary>
/// A customer's receipt for a verified payment. <c>Invoice</c> is null for wallet top-ups (they have no invoice) and
/// for a subscription receipt whose invoice has not been issued and settled yet.
/// </summary>
public sealed record ReceiptSummaryResponse(
    Guid Id,
    string Number,
    string Description,
    string Source,
    string BillingAccountOwnerType,
    string CurrencyCode,
    byte CurrencyMinorUnitExponent,
    string AmountUnit,
    decimal AmountReceived,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset PaidAtUtc,
    FinancialDocumentPaymentResponse Payment,
    FinancialDocumentReferenceResponse? Invoice,
    FinancialDocumentSubscriptionResponse? Subscription,
    Guid? WalletTransactionId);
