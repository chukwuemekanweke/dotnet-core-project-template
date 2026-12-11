namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>The persisted lines and totals of the invoice settled by a receipt's payment.</summary>
public sealed record InvoiceBreakdownResponse(
    decimal Subtotal,
    decimal TotalDiscount,
    decimal TaxAmount,
    decimal Total,
    IReadOnlyList<InvoiceLineResponse> Lines,
    IReadOnlyList<TaxBreakdownResponse> TaxBreakdown);
