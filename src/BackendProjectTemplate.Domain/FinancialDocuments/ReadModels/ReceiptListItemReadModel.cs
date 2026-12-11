using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

public sealed record ReceiptListItemReadModel(
    Guid Id,
    Guid TenantId,
    Guid BillingAccountId,
    BillingAccountOwnerType BillingAccountOwnerType,
    string Number,
    ReceiptSource Source,
    string Description,
    string RecipientName,
    string? RecipientEmail,
    string CurrencyCode,
    byte CurrencyMinorUnitExponent,
    decimal AmountReceived,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset VerifiedPaymentAtUtc,
    FinancialDocumentPaymentReadModel Payment,
    FinancialDocumentReferenceReadModel? Invoice,
    FinancialDocumentSubscriptionReadModel? Subscription,
    Guid? WalletTransactionId);
