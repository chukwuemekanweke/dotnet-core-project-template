using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;

namespace BackendProjectTemplate.Infrastructure.Persistence;

public sealed class FinancialDocumentReconciliationReadModelRepository(AppReadDbContext dbContext)
    : IFinancialDocumentReconciliationReadModelRepository
{
    public async Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListPaymentsAwaitingDocumentsAsync(
        FinancialDocumentActivationBoundary boundary,
        DateTimeOffset completedFromUtc,
        DateTimeOffset completedToUtc,
        int take,
        CancellationToken cancellationToken)
    {
        var projectActivatedAtUtc = boundary.ProjectActivatedAtUtc;
        var payments = dbContext.PaymentTransactions.AsNoTracking()
            .Where(payment =>
                payment.PaymentStatus == PaymentStatus.Succeeded &&
                payment.CompletedAtUtc >= completedFromUtc &&
                payment.CompletedAtUtc < completedToUtc)
            .Where(payment =>
                dbContext.TenantFinancialDocumentSettings.Any(settings =>
                    settings.TenantId == payment.TenantId &&
                    settings.Enabled &&
                    payment.CreatedAtUtc >= settings.AutomaticIssuanceStartsAtUtc) ||
                (projectActivatedAtUtc.HasValue &&
                 !dbContext.TenantFinancialDocumentSettings.Any(settings => settings.TenantId == payment.TenantId) &&
                 payment.CreatedAtUtc >= projectActivatedAtUtc.Value));

        var walletPayments = payments.Where(payment =>
            payment.PaymentIntent == PaymentIntent.WalletTopUp &&
            dbContext.WalletTransactions.Any(credit =>
                credit.PaymentTransactionId == payment.Id &&
                credit.TransactionType == WalletTransactionType.Credit &&
                credit.TransactionCategory == WalletTransactionCategory.WalletFunding) &&
            !dbContext.Receipts.Any(receipt =>
                receipt.TenantId == payment.TenantId &&
                receipt.PaymentTransactionId == payment.Id &&
                receipt.IssuancePurpose == ReceiptIssuancePurpose.OriginalVerifiedPayment));

        var subscriptionPayments = payments.Where(payment =>
            payment.PaymentIntent == PaymentIntent.Subscription &&
            (
                // Initial purchase: no receipt yet, or its invoice is missing or not paid.
                dbContext.SubscriptionPurchases.Any(purchase =>
                    purchase.TenantId == payment.TenantId &&
                    purchase.PaymentTransactionId == payment.Id &&
                    (!dbContext.Receipts.Any(receipt =>
                         receipt.TenantId == payment.TenantId &&
                         receipt.PaymentTransactionId == payment.Id &&
                         receipt.IssuancePurpose == ReceiptIssuancePurpose.OriginalVerifiedPayment) ||
                     !dbContext.Invoices.Any(invoice =>
                         invoice.TenantId == payment.TenantId &&
                         invoice.SubscriptionPurchaseId == purchase.Id &&
                         (invoice.Status == InvoiceStatus.Paid || invoice.Status == InvoiceStatus.Void)))) ||
                // Renewal: no receipt yet, or its issued invoice still awaits settlement. A voided renewal invoice is
                // surfaced once by the workflow and not retried here; a missing one is the renewal query's concern.
                dbContext.SubscriptionRenewalAttempts.Any(attempt =>
                    attempt.PaymentTransactionId == payment.Id &&
                    (!dbContext.Receipts.Any(receipt =>
                         receipt.TenantId == payment.TenantId &&
                         receipt.PaymentTransactionId == payment.Id &&
                         receipt.IssuancePurpose == ReceiptIssuancePurpose.OriginalVerifiedPayment) ||
                     dbContext.Invoices.Any(invoice =>
                         invoice.TenantId == payment.TenantId &&
                         invoice.SubscriptionRenewalId == attempt.RenewalId &&
                         (invoice.Status == InvoiceStatus.Issued || invoice.Status == InvoiceStatus.Overdue))))));

        var rows = await walletPayments
            .Select(payment => new { payment.TenantId, payment.Id, payment.CompletedAtUtc })
            .Concat(subscriptionPayments.Select(payment => new { payment.TenantId, payment.Id, payment.CompletedAtUtc }))
            .OrderBy(row => row.CompletedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => new FinancialDocumentReconciliationCandidate(row.TenantId, row.Id))];
    }

    public async Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListRenewalsAwaitingInvoicesAsync(
        FinancialDocumentActivationBoundary boundary,
        DateTimeOffset createdFromUtc,
        DateTimeOffset createdToUtc,
        DateTimeOffset nowUtc,
        int take,
        CancellationToken cancellationToken)
    {
        var projectActivatedAtUtc = boundary.ProjectActivatedAtUtc;
        return await dbContext.SubscriptionRenewals.AsNoTracking()
            .Where(renewal =>
                renewal.CreatedAtUtc >= createdFromUtc &&
                renewal.CreatedAtUtc < createdToUtc &&
                renewal.ExpectedPrice > 0 &&
                renewal.CollectionDeadlineUtc != null)
            .Where(renewal =>
                dbContext.TenantFinancialDocumentSettings.Any(settings =>
                    settings.TenantId == renewal.TenantId &&
                    settings.Enabled &&
                    renewal.CreatedAtUtc >= settings.AutomaticIssuanceStartsAtUtc) ||
                (projectActivatedAtUtc.HasValue &&
                 !dbContext.TenantFinancialDocumentSettings.Any(settings => settings.TenantId == renewal.TenantId) &&
                 renewal.CreatedAtUtc >= projectActivatedAtUtc.Value))
            .Where(renewal => !dbContext.Invoices.Any(invoice =>
                invoice.TenantId == renewal.TenantId && invoice.SubscriptionRenewalId == renewal.Id))
            .Where(renewal =>
                renewal.Attempts.Any(attempt => attempt.Status == SubscriptionRenewalAttemptStatus.Succeeded) ||
                (renewal.Status != SubscriptionRenewalStatus.Exhausted &&
                 renewal.Status != SubscriptionRenewalStatus.Cancelled &&
                 renewal.CollectionDeadlineUtc >= nowUtc))
            .OrderBy(renewal => renewal.CreatedAtUtc)
            .Take(take)
            .Select(renewal => new FinancialDocumentReconciliationCandidate(renewal.TenantId, renewal.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListRenewalsAwaitingVoidAsync(
        int take,
        CancellationToken cancellationToken) =>
        await (
            from invoice in dbContext.Invoices.AsNoTracking()
            join renewal in dbContext.SubscriptionRenewals.AsNoTracking() on invoice.SubscriptionRenewalId equals renewal.Id
            where invoice.SourceType == FinancialDocumentSourceType.SubscriptionRenewal &&
                (invoice.Status == InvoiceStatus.Draft ||
                 invoice.Status == InvoiceStatus.Issued ||
                 invoice.Status == InvoiceStatus.Overdue) &&
                (renewal.Status == SubscriptionRenewalStatus.Exhausted ||
                 renewal.Status == SubscriptionRenewalStatus.Cancelled) &&
                !renewal.Attempts.Any(attempt =>
                    attempt.Status == SubscriptionRenewalAttemptStatus.Succeeded ||
                    attempt.Status == SubscriptionRenewalAttemptStatus.Pending ||
                    attempt.Status == SubscriptionRenewalAttemptStatus.Submitted ||
                    attempt.Status == SubscriptionRenewalAttemptStatus.Unknown)
            orderby renewal.CompletedAtUtc
            select new FinancialDocumentReconciliationCandidate(renewal.TenantId, renewal.Id))
            .Take(take)
            .ToListAsync(cancellationToken);
}
