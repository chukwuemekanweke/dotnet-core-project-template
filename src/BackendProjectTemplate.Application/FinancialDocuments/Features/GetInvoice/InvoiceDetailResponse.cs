using BackendProjectTemplate.Application.FinancialDocuments.Reading;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetInvoice;

/// <summary>
/// Everything needed to render a customer's invoice, read from the persisted document: issuer and recipient snapshots,
/// lines, tax and totals are never rebuilt from current plan, profile, tenant or tax configuration.
/// </summary>
public sealed record InvoiceDetailResponse(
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
    DocumentPartyResponse? Issuer,
    DocumentPartyResponse? Recipient,
    IReadOnlyList<InvoiceLineResponse> Lines,
    IReadOnlyList<TaxBreakdownResponse> TaxBreakdown,
    InvoicePaymentResponse Payment,
    FinancialDocumentPaymentResponse? Settlement,
    FinancialDocumentReferenceResponse? Receipt,
    FinancialDocumentSubscriptionResponse? Subscription);
