using BackendProjectTemplate.Application.FinancialDocuments.Reading;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminReceipts;

public sealed record AdminReceiptSummaryResponse(
    Guid Id,
    string Number,
    string Description,
    string Source,
    Guid TenantId,
    Guid BillingAccountId,
    string BillingAccountOwnerType,
    string CustomerName,
    string? CustomerEmail,
    string CurrencyCode,
    byte CurrencyMinorUnitExponent,
    string AmountUnit,
    decimal AmountReceived,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset PaidAtUtc,
    AdminFinancialDocumentPaymentResponse Payment,
    FinancialDocumentReferenceResponse? Invoice,
    FinancialDocumentSubscriptionResponse? Subscription,
    Guid? WalletTransactionId);
