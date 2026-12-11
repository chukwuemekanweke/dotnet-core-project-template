namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>The persisted totals and lines of the invoice a receipt's payment settled.</summary>
public sealed record InvoiceBreakdownReadModel(
    decimal Subtotal,
    decimal TotalDiscount,
    decimal TaxAmount,
    decimal GrandTotal,
    IReadOnlyList<InvoiceLineReadModel> Lines);
