using BackendProjectTemplate.Application.FinancialDocuments.Reading;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;

/// <summary>
/// A customer's issued invoice. <c>Status</c> is the persisted lifecycle state; <c>DisplayStatus</c> additionally derives
/// <c>Overdue</c> from the due date. Amounts are decimal major units of <c>CurrencyCode</c>.
/// </summary>
public sealed record InvoiceSummaryResponse(
    Guid Id,
    string Number,
    string? Description,
    string Status,
    string DisplayStatus,
    bool IsOverdue,
    string SourceType,
    string BillingAccountOwnerType,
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
