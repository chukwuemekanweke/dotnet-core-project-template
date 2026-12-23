namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoiceStatistics;

public sealed record AdminInvoiceStatisticsResponse(
    string CurrencyCode,
    int CurrencyDecimalPlaces,
    int InvoiceCount,
    decimal Invoiced,
    decimal Collected,
    decimal Outstanding,
    decimal Overdue);
