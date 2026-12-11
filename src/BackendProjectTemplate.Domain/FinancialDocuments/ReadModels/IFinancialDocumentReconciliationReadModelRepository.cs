namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// Finds operations at or after their tenant's activation boundary whose automatic documents are incomplete. Every
/// query is bounded by a window and a row limit; historical operations before the boundary are never returned.
/// </summary>
public interface IFinancialDocumentReconciliationReadModelRepository
{
    /// <summary>
    /// Succeeded subscription payments, and wallet top-ups with a committed credit, completed in the window that lack
    /// an original receipt, or whose purchase invoice is missing or unpaid, or whose issued renewal invoice is unpaid.
    /// </summary>
    Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListPaymentsAwaitingDocumentsAsync(
        FinancialDocumentActivationBoundary boundary,
        DateTimeOffset completedFromUtc,
        DateTimeOffset completedToUtc,
        int take,
        CancellationToken cancellationToken);

    /// <summary>Billable renewals created in the window with no invoice, still collectible or already paid.</summary>
    Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListRenewalsAwaitingInvoicesAsync(
        FinancialDocumentActivationBoundary boundary,
        DateTimeOffset createdFromUtc,
        DateTimeOffset createdToUtc,
        DateTimeOffset nowUtc,
        int take,
        CancellationToken cancellationToken);

    /// <summary>Renewals whose obligation is extinguished while their invoice is still unpaid and not void.</summary>
    Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListRenewalsAwaitingVoidAsync(
        int take,
        CancellationToken cancellationToken);
}
