using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Microsoft.EntityFrameworkCore;

namespace BackendProjectTemplate.Infrastructure.Persistence;

/// <summary>
/// Mirrors the document consumers' eligibility: wallet top-ups and initial purchases are eligible from their payment's
/// creation, renewal payments from their renewal's creation, so one obligation is documented entirely or not at all.
/// </summary>
public sealed class FinancialDocumentReconciliationReadModelRepository(AppReadDbContext dbContext)
    : IFinancialDocumentReconciliationReadModelRepository
{
    public async Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListPaymentsAwaitingDocumentsAsync(
        FinancialDocumentReconciliationQuery query,
        CancellationToken cancellationToken)
    {
        var payments = Requestable(
            dbContext.PaymentTransactions.AsNoTracking()
                .Where(payment =>
                    payment.PaymentStatus == PaymentStatus.Succeeded &&
                    payment.CompletedAtUtc >= query.FromUtc &&
                    payment.CompletedAtUtc < query.ToUtc),
            query);
        var paymentsEligibleAtCreation = EligibleAtCreation(payments, query.Boundary);
        var eligibleRenewals = EligibleAtCreation(dbContext.SubscriptionRenewals.AsNoTracking(), query.Boundary);
        var originalReceipts = dbContext.Receipts.AsNoTracking()
            .Where(receipt => receipt.IssuancePurpose == ReceiptIssuancePurpose.OriginalVerifiedPayment);
        var invoices = dbContext.Invoices.AsNoTracking();

        // Only a credit that satisfies the receipt's wallet invariants makes a top-up eligible; anything else would be
        // re-requested without ever producing a receipt.
        var walletPayments = paymentsEligibleAtCreation.Where(payment =>
            payment.PaymentIntent == PaymentIntent.WalletTopUp &&
            dbContext.WalletTransactions.Any(credit =>
                credit.PaymentTransactionId == payment.Id &&
                credit.TransactionType == WalletTransactionType.Credit &&
                credit.TransactionCategory == WalletTransactionCategory.WalletFunding &&
                credit.Amount == payment.Amount &&
                credit.CurrencyId == payment.CurrencyId &&
                dbContext.Wallets.Any(wallet =>
                    wallet.Id == credit.WalletId &&
                    wallet.TenantId == payment.TenantId &&
                    wallet.StakeholderId == payment.StakeholderId &&
                    wallet.CurrencyId == payment.CurrencyId)) &&
            !originalReceipts.Any(receipt => receipt.TenantId == payment.TenantId && receipt.PaymentTransactionId == payment.Id));

        // Initial purchase: no invoice paid by this payment (missing, draft or unsettled) or no receipt. A void invoice
        // needs manual recovery, so it is never re-requested.
        var purchasePayments = paymentsEligibleAtCreation.Where(payment =>
            payment.PaymentIntent == PaymentIntent.Subscription &&
            dbContext.SubscriptionPurchases.Any(purchase =>
                purchase.TenantId == payment.TenantId &&
                purchase.PaymentTransactionId == payment.Id &&
                !invoices.Any(invoice =>
                    invoice.TenantId == payment.TenantId &&
                    invoice.SubscriptionPurchaseId == purchase.Id &&
                    invoice.Status == InvoiceStatus.Void) &&
                (!invoices.Any(invoice =>
                     invoice.TenantId == payment.TenantId &&
                     invoice.SubscriptionPurchaseId == purchase.Id &&
                     invoice.Status == InvoiceStatus.Paid &&
                     invoice.SettlementPaymentTransactionId == payment.Id) ||
                 !originalReceipts.Any(receipt =>
                     receipt.TenantId == payment.TenantId && receipt.PaymentTransactionId == payment.Id))));

        // Renewal payment: a billable renewal with a persisted deadline needs an invoice paid by this payment, and
        // every eligible renewal payment needs a receipt. A void renewal invoice is a late payment for manual recovery.
        var renewalPayments = payments.Where(payment =>
            payment.PaymentIntent == PaymentIntent.Subscription &&
            dbContext.SubscriptionRenewalAttempts.Any(attempt =>
                attempt.PaymentTransactionId == payment.Id &&
                eligibleRenewals.Any(renewal =>
                    renewal.Id == attempt.RenewalId &&
                    renewal.TenantId == payment.TenantId &&
                    !invoices.Any(invoice =>
                        invoice.TenantId == renewal.TenantId &&
                        invoice.SubscriptionRenewalId == renewal.Id &&
                        invoice.Status == InvoiceStatus.Void) &&
                    ((renewal.ExpectedPrice > 0 &&
                      renewal.CollectionDeadlineUtc != null &&
                      !invoices.Any(invoice =>
                          invoice.TenantId == renewal.TenantId &&
                          invoice.SubscriptionRenewalId == renewal.Id &&
                          invoice.Status == InvoiceStatus.Paid &&
                          invoice.SettlementPaymentTransactionId == payment.Id)) ||
                     !originalReceipts.Any(receipt =>
                         receipt.TenantId == payment.TenantId && receipt.PaymentTransactionId == payment.Id)))));

        var rows = await walletPayments
            .Select(payment => new { payment.TenantId, payment.Id, payment.CompletedAtUtc })
            .Concat(purchasePayments.Select(payment => new { payment.TenantId, payment.Id, payment.CompletedAtUtc }))
            .Concat(renewalPayments.Select(payment => new { payment.TenantId, payment.Id, payment.CompletedAtUtc }))
            .OrderBy(row => row.CompletedAtUtc)
            .ThenBy(row => row.Id)
            .Take(query.Take)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => new FinancialDocumentReconciliationCandidate(row.TenantId, row.Id))];
    }

    public async Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListRenewalsAwaitingInvoicesAsync(
        FinancialDocumentReconciliationQuery query,
        CancellationToken cancellationToken)
    {
        var renewals = EligibleAtCreation(dbContext.SubscriptionRenewals.AsNoTracking(), query.Boundary)
            .Where(renewal =>
                renewal.CreatedAtUtc >= query.FromUtc &&
                renewal.CreatedAtUtc < query.ToUtc &&
                renewal.ExpectedPrice > 0 &&
                renewal.CollectionDeadlineUtc != null &&
                renewal.CollectionDeadlineUtc >= query.NowUtc &&
                renewal.Status != SubscriptionRenewalStatus.Exhausted &&
                renewal.Status != SubscriptionRenewalStatus.Cancelled &&
                !renewal.Attempts.Any(attempt => attempt.Status == SubscriptionRenewalAttemptStatus.Succeeded) &&
                // No invoice yet, or only a draft whose issuance was interrupted.
                !dbContext.Invoices.Any(invoice =>
                    invoice.TenantId == renewal.TenantId &&
                    invoice.SubscriptionRenewalId == renewal.Id &&
                    invoice.Status != InvoiceStatus.Draft) &&
                !dbContext.FinancialDocumentReconciliationRequests.Any(request =>
                    request.Operation == FinancialDocumentReconciliationOperation.RenewalInvoice &&
                    request.SourceId == renewal.Id &&
                    (request.RequestCount >= query.MaxRequests ||
                     request.LastRequestedAtUtc > query.RequestableBeforeUtc ||
                     (request.LastCommandMessageId.HasValue && dbContext.OutboxMessages.Any(message =>
                         message.MessageId == request.LastCommandMessageId.Value && message.SentAtUtc == null)))));

        return await renewals
            .OrderBy(renewal => renewal.CreatedAtUtc)
            .ThenBy(renewal => renewal.Id)
            .Take(query.Take)
            .Select(renewal => new FinancialDocumentReconciliationCandidate(renewal.TenantId, renewal.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FinancialDocumentReconciliationCandidate>> ListRenewalsAwaitingVoidAsync(
        FinancialDocumentReconciliationQuery query,
        CancellationToken cancellationToken) =>
        await (
            from invoice in dbContext.Invoices.AsNoTracking()
            join renewal in dbContext.SubscriptionRenewals.AsNoTracking() on invoice.SubscriptionRenewalId equals renewal.Id
            where invoice.SourceType == FinancialDocumentSourceType.SubscriptionRenewal &&
                invoice.TenantId == renewal.TenantId &&
                (invoice.Status == InvoiceStatus.Draft ||
                 invoice.Status == InvoiceStatus.Issued ||
                 invoice.Status == InvoiceStatus.Overdue) &&
                (renewal.Status == SubscriptionRenewalStatus.Exhausted ||
                 renewal.Status == SubscriptionRenewalStatus.Cancelled) &&
                !renewal.Attempts.Any(attempt =>
                    attempt.Status == SubscriptionRenewalAttemptStatus.Succeeded ||
                    attempt.Status == SubscriptionRenewalAttemptStatus.Pending ||
                    attempt.Status == SubscriptionRenewalAttemptStatus.Submitted ||
                    attempt.Status == SubscriptionRenewalAttemptStatus.Unknown) &&
                !dbContext.FinancialDocumentReconciliationRequests.Any(request =>
                    request.Operation == FinancialDocumentReconciliationOperation.RenewalVoid &&
                    request.SourceId == renewal.Id &&
                    (request.RequestCount >= query.MaxRequests ||
                     request.LastRequestedAtUtc > query.RequestableBeforeUtc ||
                     (request.LastCommandMessageId.HasValue && dbContext.OutboxMessages.Any(message =>
                         message.MessageId == request.LastCommandMessageId.Value && message.SentAtUtc == null))))
            orderby renewal.CompletedAtUtc, renewal.Id
            select new FinancialDocumentReconciliationCandidate(renewal.TenantId, renewal.Id))
            .Take(query.Take)
            .ToListAsync(cancellationToken);

    private IQueryable<PaymentTransaction> Requestable(
        IQueryable<PaymentTransaction> payments,
        FinancialDocumentReconciliationQuery query) =>
        payments.Where(payment => !dbContext.FinancialDocumentReconciliationRequests.Any(request =>
            request.Operation == FinancialDocumentReconciliationOperation.PaymentDocuments &&
            request.SourceId == payment.Id &&
            (request.RequestCount >= query.MaxRequests ||
             request.LastRequestedAtUtc > query.RequestableBeforeUtc ||
             (request.LastCommandMessageId.HasValue && dbContext.OutboxMessages.Any(message =>
                 message.MessageId == request.LastCommandMessageId.Value && message.SentAtUtc == null)))));

    /// <summary>
    /// The tenant's own settings decide when present (an explicit disable is never overridden); otherwise the enabled
    /// project fallback's boundary applies.
    /// </summary>
    private IQueryable<PaymentTransaction> EligibleAtCreation(
        IQueryable<PaymentTransaction> payments,
        FinancialDocumentActivationBoundary boundary)
    {
        var projectActivatedAtUtc = boundary.ProjectActivatedAtUtc;
        return payments.Where(payment =>
            dbContext.TenantFinancialDocumentSettings.Any(settings =>
                settings.TenantId == payment.TenantId &&
                settings.Enabled &&
                payment.CreatedAtUtc >= settings.AutomaticIssuanceStartsAtUtc) ||
            (projectActivatedAtUtc.HasValue &&
             !dbContext.TenantFinancialDocumentSettings.Any(settings => settings.TenantId == payment.TenantId) &&
             payment.CreatedAtUtc >= projectActivatedAtUtc.Value));
    }

    private IQueryable<SubscriptionRenewal> EligibleAtCreation(
        IQueryable<SubscriptionRenewal> renewals,
        FinancialDocumentActivationBoundary boundary)
    {
        var projectActivatedAtUtc = boundary.ProjectActivatedAtUtc;
        return renewals.Where(renewal =>
            dbContext.TenantFinancialDocumentSettings.Any(settings =>
                settings.TenantId == renewal.TenantId &&
                settings.Enabled &&
                renewal.CreatedAtUtc >= settings.AutomaticIssuanceStartsAtUtc) ||
            (projectActivatedAtUtc.HasValue &&
             !dbContext.TenantFinancialDocumentSettings.Any(settings => settings.TenantId == renewal.TenantId) &&
             renewal.CreatedAtUtc >= projectActivatedAtUtc.Value));
    }
}
