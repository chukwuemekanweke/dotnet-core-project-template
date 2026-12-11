namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>Persisted line tax grouped by tax snapshot; <c>TaxableAmount</c> is the lines' subtotal less discount.</summary>
public sealed record TaxBreakdownResponse(
    string TaxPolicyType,
    string TaxCode,
    decimal TaxRate,
    decimal TaxableAmount,
    decimal TaxAmount);
