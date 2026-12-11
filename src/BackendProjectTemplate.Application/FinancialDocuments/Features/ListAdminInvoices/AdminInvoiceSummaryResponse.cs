using BackendProjectTemplate.Application.FinancialDocuments.Reading;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminInvoices;

/// <summary>
/// An invoice in the administrative list. <c>CustomerName</c> and <c>CustomerEmail</c> come from the persisted recipient
/// snapshot. <c>Number</c> is null only for drafts, which are listed only when requested with <c>status=Draft</c>.
/// </summary>
public sealed record AdminInvoiceSummaryResponse(
    Guid Id,
    string? Number,
    string? Description,
    string Status,
    string DisplayStatus,
    bool IsOverdue,
    string SourceType,
    Guid TenantId,
    Guid BillingAccountId,
    string BillingAccountOwnerType,
    string? CustomerName,
    string? CustomerEmail,
    string CurrencyCode,
    byte CurrencyMinorUnitExponent,
    string AmountUnit,
    decimal Subtotal,
    decimal TotalDiscount,
    decimal TaxAmount,
    decimal Total,
    decimal AmountPaid,
    decimal AmountDue,
    DateTimeOffset? IssuedAtUtc,
    DateTimeOffset? DueAtUtc,
    DateTimeOffset? PaidAtUtc,
    DateTimeOffset? VoidedAtUtc,
    InvoicePaymentResponse Payment,
    FinancialDocumentReferenceResponse? Receipt,
    FinancialDocumentSubscriptionResponse? Subscription);
