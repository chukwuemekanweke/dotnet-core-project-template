namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>A persisted invoice line. Amounts are actual currency amounts; <c>Total = Subtotal - Discount + TaxAmount</c>.</summary>
public sealed record InvoiceLineResponse(
    int Sequence,
    string Description,
    decimal Quantity,
    decimal UnitAmount,
    decimal Discount,
    decimal Subtotal,
    string TaxPolicyType,
    string TaxCode,
    decimal TaxRate,
    decimal TaxAmount,
    decimal Total);
