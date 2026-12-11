namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ReconcileFinancialDocuments;

public sealed record FinancialDocumentReconciliationResult(int Payments, int RenewalInvoices, int RenewalVoids)
{
    public int Total => Payments + RenewalInvoices + RenewalVoids;
}
