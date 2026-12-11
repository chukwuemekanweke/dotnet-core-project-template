namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

public sealed record InvoiceLineReadModel(
    int Sequence,
    string Description,
    decimal Quantity,
    decimal UnitAmount,
    decimal Discount,
    decimal Subtotal,
    TaxPolicyType TaxPolicyType,
    string TaxCode,
    decimal TaxRate,
    decimal TaxAmount,
    decimal Total);
