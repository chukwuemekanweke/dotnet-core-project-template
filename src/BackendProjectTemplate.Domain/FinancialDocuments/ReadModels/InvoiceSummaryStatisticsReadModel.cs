namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>Currency-isolated invoice amounts. Drafts and void invoices never contribute.</summary>
public sealed record InvoiceSummaryStatisticsReadModel(
    string CurrencyCode,
    int CurrencyDecimalPlaces,
    int InvoiceCount,
    decimal Invoiced,
    decimal Collected,
    decimal Outstanding,
    decimal Overdue);
