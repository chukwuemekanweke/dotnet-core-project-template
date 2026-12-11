using BackendProjectTemplate.Application.FinancialDocuments.Reading;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetReceipt;

/// <summary>
/// Everything needed to render a customer's receipt. <c>InvoiceBreakdown</c> carries the settled invoice's persisted lines
/// and tax when an invoice exists; wallet top-up receipts have none and are rendered from <c>Description</c> and
/// <c>AmountReceived</c>.
/// </summary>
public sealed record ReceiptDetailResponse(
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
    DocumentPartyResponse Issuer,
    DocumentPartyResponse Recipient,
    FinancialDocumentPaymentResponse Payment,
    FinancialDocumentReferenceResponse? Invoice,
    InvoiceBreakdownResponse? InvoiceBreakdown,
    FinancialDocumentSubscriptionResponse? Subscription,
    Guid? WalletTransactionId);
