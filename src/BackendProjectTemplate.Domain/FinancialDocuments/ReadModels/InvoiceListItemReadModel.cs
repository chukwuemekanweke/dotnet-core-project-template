using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

public sealed record InvoiceListItemReadModel(
    Guid Id,
    Guid TenantId,
    Guid BillingAccountId,
    BillingAccountOwnerType BillingAccountOwnerType,
    string? Number,
    InvoiceStatus Status,
    FinancialDocumentSourceType SourceType,
    string? Description,
    string? RecipientName,
    string? RecipientEmail,
    string CurrencyCode,
    byte CurrencyDecimalPlaces,
    decimal Subtotal,
    decimal TotalDiscount,
    decimal TaxAmount,
    decimal GrandTotal,
    DateTimeOffset? IssuedAtUtc,
    DateTimeOffset? DueAtUtc,
    DateTimeOffset? PaidAtUtc,
    DateTimeOffset? VoidedAtUtc,
    FinancialDocumentSubscriptionReadModel? Subscription,
    InvoiceCollectionReadModel? Collection,
    FinancialDocumentReferenceReadModel? Receipt);
