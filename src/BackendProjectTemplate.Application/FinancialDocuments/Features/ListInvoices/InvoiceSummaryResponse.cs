using BackendProjectTemplate.Application.FinancialDocuments.Reading;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;

/// <summary>
/// A customer's issued invoice. <c>Status</c> is the persisted lifecycle state; <c>DisplayStatus</c> additionally derives
/// <c>Overdue</c> from the due date. Amounts are actual <c>CurrencyCode</c> amounts.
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
