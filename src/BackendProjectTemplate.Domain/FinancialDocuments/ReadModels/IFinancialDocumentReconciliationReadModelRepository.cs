namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// Finds operations at or after their tenant's activation boundary whose automatic documents are incomplete, using the
/// same eligibility rules as the document consumers. Every query is bounded by a window and a row limit, skips
/// operations whose previous request is still in flight or whose request budget is spent, and never returns
/// historical operations before the boundary.
/// </summary>
public interface IFinancialDocumentReconciliationReadModelRepository
{
    /// <summary>
    /// Succeeded payments completed in the window whose documents are incomplete: a wallet top-up with a committed
    /// exact wallet credit but no original receipt; an initial purchase without a paid invoice settled by it or without
    /// a receipt; or a renewal payment whose billable renewal lacks an invoice paid by it, or which lacks a receipt.
    /// Purchases and renewals whose invoice is void are left for manual recovery.
    /// </summary>
    Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListPaymentsAwaitingDocumentsAsync(
        FinancialDocumentReconciliationQuery query,
        CancellationToken cancellationToken);

    /// <summary>
    /// Unpaid billable renewals created in the window whose collection is still open and that have no invoice or only
    /// a draft. Paid renewals are reconciled through their payment.
    /// </summary>
    Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListRenewalsAwaitingInvoicesAsync(
        FinancialDocumentReconciliationQuery query,
        CancellationToken cancellationToken);

    /// <summary>Renewals whose obligation is extinguished while their invoice is still unpaid and not void.</summary>
    Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListRenewalsAwaitingVoidAsync(
        FinancialDocumentReconciliationQuery query,
        CancellationToken cancellationToken);
}
