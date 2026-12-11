using BackendProjectTemplate.Application.FinancialDocuments.Reading;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminReceipt;

public sealed record AdminReceiptDetailResponse(
    Guid Id,
    string Number,
    string Description,
    string Source,
    Guid TenantId,
    Guid BillingAccountId,
    string BillingAccountOwnerType,
    string BillingAccountDisplayName,
    string CurrencyCode,
    byte CurrencyMinorUnitExponent,
    string AmountUnit,
    decimal AmountReceived,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset PaidAtUtc,
    int DocumentVersion,
    DocumentPartyResponse Issuer,
    DocumentPartyResponse Recipient,
    AdminFinancialDocumentPaymentResponse Payment,
    FinancialDocumentReferenceResponse? Invoice,
    InvoiceBreakdownResponse? InvoiceBreakdown,
    FinancialDocumentSubscriptionResponse? Subscription,
    Guid? WalletTransactionId);
