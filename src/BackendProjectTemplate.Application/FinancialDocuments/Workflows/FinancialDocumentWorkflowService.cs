using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.SettleInvoice;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Microsoft.Extensions.Logging;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Application.FinancialDocuments.Workflows;

/// <summary>
/// Turns committed business operations into financial documents. Every entry point takes identifiers only, reloads
/// the authoritative records and is idempotent, so outbox redelivery, reconciliation and concurrent workers converge
/// on one invoice per obligation, one settlement per invoice and one original receipt per payment. Each document step
/// commits on its own; a later step failing never undoes an earlier one, and none of them can roll back the payment,
/// wallet credit or subscription operation that requested it.
/// </summary>
public sealed class FinancialDocumentWorkflowService(
    IRepository<Invoice> invoiceRepository,
    IRepository<Receipt> receiptRepository,
    IRepository<PaymentTransaction> paymentRepository,
    IRepository<BillingAccount> billingAccountRepository,
    IRepository<Currency> currencyRepository,
    IRepository<SubscriptionPurchase> purchaseRepository,
    IRepository<SubscriptionRenewal> renewalRepository,
    IRepository<SubscriptionAggregate> subscriptionRepository,
    FinancialDocumentIssuanceContextResolver contextResolver,
    IssueInvoiceHandler issueInvoiceHandler,
    SettleInvoiceHandler settleInvoiceHandler,
    IssueReceiptHandler issueReceiptHandler,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<FinancialDocumentWorkflowService> logger)
{
    public const string RenewalWorkflowActor = "system:subscription-renewal";

    /// <summary>
    /// Documents a successful full payment: the initial purchase invoice (issued and settled atomically) and receipt,
    /// the renewal invoice settlement and receipt, or the wallet funding receipt once the credit has committed.
    /// </summary>
    public async Task ProcessPaymentAsync(Guid tenantId, Guid paymentTransactionId, CancellationToken cancellationToken)
    {
        var payment = await paymentRepository.FirstOrDefaultAsync(
            new PaymentTransactionByTenantAndIdSpecification(tenantId, paymentTransactionId),
            cancellationToken);
        if (payment is null)
        {
            logger.LogWarning(
                "Financial-document processing found no payment {PaymentTransactionId} for tenant {TenantId}.",
                paymentTransactionId,
                tenantId);
            return;
        }

        if (payment.PaymentStatus != PaymentStatus.Succeeded || !payment.CompletedAtUtc.HasValue)
        {
            // Underpaid collections are never documented: no receipt for what was requested and no partial settlement.
            logger.Log(
                payment.PaymentStatus == PaymentStatus.Underpaid ? LogLevel.Warning : LogLevel.Information,
                "Financial-document processing skipped payment {PaymentTransactionId} for tenant {TenantId} with status {PaymentStatus}.",
                payment.Id,
                tenantId,
                payment.PaymentStatus);
            return;
        }

        switch (payment.PaymentIntent)
        {
            case PaymentIntent.WalletTopUp:
                await ProcessWalletPaymentAsync(payment, cancellationToken);
                break;
            case PaymentIntent.Subscription:
                await ProcessSubscriptionPaymentAsync(payment, cancellationToken);
                break;
            default:
                logger.LogWarning(
                    "Financial-document processing rejected unsupported payment intent {PaymentIntent} for payment {PaymentTransactionId}.",
                    payment.PaymentIntent,
                    payment.Id);
                break;
        }
    }

    /// <summary>Issues the invoice for a billable renewal obligation as soon as the renewal charging process begins.</summary>
    public async Task IssueRenewalInvoiceAsync(Guid tenantId, Guid renewalId, CancellationToken cancellationToken)
    {
        var renewal = await renewalRepository.FirstOrDefaultAsync(new SubscriptionRenewalByIdSpecification(renewalId), cancellationToken);
        if (renewal is null || renewal.TenantId != tenantId)
        {
            logger.LogWarning(
                "Renewal invoice issuance found no renewal {RenewalId} for tenant {TenantId}.",
                renewalId,
                tenantId);
            return;
        }

        await EnsureRenewalInvoiceAsync(renewal, null, cancellationToken);
    }

    /// <summary>
    /// Voids the unpaid renewal invoice once the obligation is conclusively extinguished. A stale, early or duplicate
    /// request is harmless: nothing is voided while an attempt is unresolved or after any attempt succeeded.
    /// </summary>
    public async Task VoidRenewalInvoiceAsync(
        Guid tenantId,
        Guid renewalId,
        string reason,
        CancellationToken cancellationToken)
    {
        var renewal = await renewalRepository.FirstOrDefaultAsync(new SubscriptionRenewalByIdSpecification(renewalId), cancellationToken);
        if (renewal is null || renewal.TenantId != tenantId)
        {
            logger.LogWarning("Renewal invoice voiding found no renewal {RenewalId} for tenant {TenantId}.", renewalId, tenantId);
            return;
        }

        if (!renewal.IsObligationExtinguished)
        {
            if (renewal.HasUnresolvedAttempt)
            {
                logger.LogWarning(
                    "Renewal invoice for renewal {RenewalId} was not voided because a payment attempt is still unresolved.",
                    renewal.Id);
            }
            else
            {
                logger.LogInformation(
                    "Renewal invoice for renewal {RenewalId} was not voided because the renewal is {RenewalStatus} and not conclusively unpaid.",
                    renewal.Id,
                    renewal.Status);
            }

            return;
        }

        var invoice = await invoiceRepository.FirstOrDefaultAsync(
            new InvoiceBySubscriptionRenewalSpecification(tenantId, renewal.Id),
            cancellationToken);
        if (invoice is null || invoice.Status is InvoiceStatus.Void or InvoiceStatus.Paid)
        {
            return;
        }

        invoice.Void(reason, RenewalWorkflowActor, timeProvider.GetUtcNow());
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (FinancialDocumentConcurrencyException)
        {
            // A concurrent settlement or void won; redelivery re-evaluates committed state.
            unitOfWork.DiscardChanges();
            throw;
        }

        logger.LogInformation(
            "Renewal invoice {InvoiceId} for renewal {RenewalId} was voided because the obligation was extinguished.",
            invoice.Id,
            renewal.Id);
    }

    private async Task ProcessWalletPaymentAsync(PaymentTransaction payment, CancellationToken cancellationToken)
    {
        var billingAccount = await billingAccountRepository.FirstOrDefaultAsync(
            new BillingAccountByOwnerSpecification(payment.TenantId, BillingAccountOwnerType.Stakeholder, payment.StakeholderId),
            cancellationToken);
        if (billingAccount is null)
        {
            logger.LogError(
                "Wallet payment {PaymentTransactionId} for tenant {TenantId} has no stakeholder BillingAccount.",
                payment.Id,
                payment.TenantId);
            return;
        }

        var context = await contextResolver.ResolveAsync(
            payment.TenantId,
            billingAccount.Id,
            payment.StakeholderId,
            payment.CreatedAtUtc,
            cancellationToken);
        if (context is not null)
        {
            await EnsureReceiptAsync(payment, billingAccount.Id, context, cancellationToken);
        }
    }

    private async Task ProcessSubscriptionPaymentAsync(PaymentTransaction payment, CancellationToken cancellationToken)
    {
        var purchase = await purchaseRepository.FirstOrDefaultAsync(
            new SubscriptionPurchaseByTenantAndPaymentSpecification(payment.TenantId, payment.Id),
            cancellationToken);
        if (purchase is not null)
        {
            await ProcessInitialPurchaseAsync(payment, purchase, cancellationToken);
            return;
        }

        var renewal = await renewalRepository.FirstOrDefaultAsync(
            new SubscriptionRenewalByPaymentTransactionSpecification(payment.Id),
            cancellationToken);
        if (renewal is null || renewal.TenantId != payment.TenantId)
        {
            logger.LogError(
                "Subscription payment {PaymentTransactionId} for tenant {TenantId} has no purchase or renewal source.",
                payment.Id,
                payment.TenantId);
            return;
        }

        await ProcessRenewalPaymentAsync(payment, renewal, cancellationToken);
    }

    private async Task ProcessInitialPurchaseAsync(
        PaymentTransaction payment,
        SubscriptionPurchase purchase,
        CancellationToken cancellationToken)
    {
        if (!payment.ExpiresAtUtc.HasValue)
        {
            logger.LogError(
                "Initial purchase payment {PaymentTransactionId} has no original expiry to use as its invoice due date.",
                payment.Id);
            return;
        }

        var context = await contextResolver.ResolveAsync(
            payment.TenantId,
            purchase.BillingAccountId,
            payment.StakeholderId,
            payment.CreatedAtUtc,
            cancellationToken);
        if (context is null)
        {
            return;
        }

        var invoice = await invoiceRepository.FirstOrDefaultAsync(
            new InvoiceBySubscriptionPurchaseSpecification(payment.TenantId, purchase.Id),
            cancellationToken);
        if (invoice is null)
        {
            var currency = await LoadCurrencyAsync(payment.CurrencyId, cancellationToken);
            var attribution = InvoiceSourceAttribution.ForSubscriptionPurchase(context.BillingAccount, purchase, payment, currency);

            // States what was bought and paid for, never that the subscription was activated.
            invoice = await CreateDraftAsync(
                attribution,
                currency,
                context,
                $"Subscription plan {purchase.PlanCode} ({purchase.BillingInterval})",
                () => invoiceRepository.FirstOrDefaultAsync(
                    new InvoiceBySubscriptionPurchaseSpecification(payment.TenantId, purchase.Id),
                    cancellationToken),
                cancellationToken);
        }

        // The purchase is already paid, so the invoice is issued and settled atomically, keeping the original payment
        // expiry as its due date even when it is processed after that deadline.
        invoice = await IssueDraftAsync(invoice, payment.ExpiresAtUtc.Value, payment.Id, cancellationToken);
        if (invoice is null || !await EnsureSettledAsync(invoice, payment, cancellationToken))
        {
            return;
        }

        await EnsureReceiptAsync(payment, purchase.BillingAccountId, context, cancellationToken);
    }

    private async Task ProcessRenewalPaymentAsync(
        PaymentTransaction payment,
        SubscriptionRenewal renewal,
        CancellationToken cancellationToken)
    {
        var invoice = await EnsureRenewalInvoiceAsync(renewal, payment.Id, cancellationToken);
        if (invoice is not null && !await EnsureSettledAsync(invoice, payment, cancellationToken))
        {
            return;
        }

        var context = await contextResolver.ResolveAsync(
            payment.TenantId,
            renewal.BillingAccountId,
            payment.StakeholderId,
            payment.CreatedAtUtc,
            cancellationToken);
        if (context is not null)
        {
            await EnsureReceiptAsync(payment, renewal.BillingAccountId, context, cancellationToken);
        }
    }

    /// <param name="verifiedPaymentId">
    /// A succeeded payment of this renewal already proven by the caller; the provider can confirm it before the renewal
    /// attempt itself is marked succeeded.
    /// </param>
    private async Task<Invoice?> EnsureRenewalInvoiceAsync(
        SubscriptionRenewal renewal,
        Guid? verifiedPaymentId,
        CancellationToken cancellationToken)
    {
        if (renewal.ExpectedPrice <= 0)
        {
            logger.LogInformation("Renewal {RenewalId} is not billable; no invoice is issued.", renewal.Id);
            return null;
        }

        var settlementPaymentId = renewal.SucceededAttempt?.PaymentTransactionId ?? verifiedPaymentId;
        var invoice = await invoiceRepository.FirstOrDefaultAsync(
            new InvoiceBySubscriptionRenewalSpecification(renewal.TenantId, renewal.Id),
            cancellationToken);
        if (invoice is null)
        {
            if (!CanStartRenewalInvoice(renewal, settlementPaymentId))
            {
                return null;
            }

            invoice = await CreateRenewalDraftAsync(renewal, cancellationToken);
            if (invoice is null)
            {
                return null;
            }
        }

        if (invoice.Status != InvoiceStatus.Draft || !renewal.CollectionDeadlineUtc.HasValue)
        {
            return invoice;
        }

        // A draft can only be issued while collection is still open, or retrospectively when a payment already settled it.
        if (settlementPaymentId is null && timeProvider.GetUtcNow() > renewal.CollectionDeadlineUtc.Value)
        {
            logger.LogInformation(
                "Renewal invoice draft {InvoiceId} for renewal {RenewalId} was not issued because collection ended unpaid.",
                invoice.Id,
                renewal.Id);
            return invoice;
        }

        return await IssueDraftAsync(invoice, renewal.CollectionDeadlineUtc.Value, settlementPaymentId, cancellationToken);
    }

    private bool CanStartRenewalInvoice(SubscriptionRenewal renewal, Guid? settlementPaymentId)
    {
        string? reason = null;
        if (renewal.IsObligationExtinguished && settlementPaymentId is null)
        {
            reason = "the obligation was already extinguished";
        }
        else if (!renewal.CollectionDeadlineUtc.HasValue)
        {
            reason = "it predates the persisted collection deadline";
        }
        else if (settlementPaymentId is null && timeProvider.GetUtcNow() > renewal.CollectionDeadlineUtc.Value)
        {
            reason = "collection ended unpaid";
        }

        if (reason is not null)
        {
            logger.LogInformation(
                "No invoice was issued for renewal {RenewalId} because {Reason}.",
                renewal.Id,
                reason);
        }

        return reason is null;
    }

    private async Task<Invoice?> CreateRenewalDraftAsync(SubscriptionRenewal renewal, CancellationToken cancellationToken)
    {
        // The renewal charges reuse the subscription's last successful payer as their identity; the invoice recipient
        // follows the same rule so the renewal invoice and its receipt name the same customer.
        var subscription = await subscriptionRepository.FirstOrDefaultAsync(
            new SubscriptionForFulfillmentSpecification(renewal.SubscriptionId),
            cancellationToken);
        var identityPayment = subscription?.LastSuccessfulPaymentTransactionId is { } identityPaymentId
            ? await paymentRepository.GetByIdAsync(identityPaymentId, cancellationToken)
            : null;
        if (subscription is null || identityPayment is null || identityPayment.TenantId != renewal.TenantId)
        {
            logger.LogError(
                "Renewal {RenewalId} for tenant {TenantId} has no authoritative payer identity for its invoice.",
                renewal.Id,
                renewal.TenantId);
            return null;
        }

        var context = await contextResolver.ResolveAsync(
            renewal.TenantId,
            renewal.BillingAccountId,
            identityPayment.StakeholderId,
            renewal.CreatedAtUtc,
            cancellationToken);
        if (context is null)
        {
            return null;
        }

        var currency = await LoadCurrencyAsync(renewal.CurrencyId, cancellationToken);
        var attribution = InvoiceSourceAttribution.ForSubscriptionRenewal(context.BillingAccount, renewal, currency);
        return await CreateDraftAsync(
            attribution,
            currency,
            context,
            $"Subscription renewal for {renewal.TargetPeriodStartUtc:yyyy-MM-dd} to {renewal.TargetPeriodEndUtc:yyyy-MM-dd}",
            () => invoiceRepository.FirstOrDefaultAsync(
                new InvoiceBySubscriptionRenewalSpecification(renewal.TenantId, renewal.Id),
                cancellationToken),
            cancellationToken);
    }

    private async Task<Invoice?> CreateDraftAsync(
        InvoiceSourceAttribution attribution,
        FinancialDocumentCurrency currency,
        FinancialDocumentIssuanceContextResolver.ResolvedContext context,
        string description,
        Func<Task<Invoice?>> reloadCommitted,
        CancellationToken cancellationToken)
    {
        var draft = Invoice.CreateDraft(attribution, currency);
        draft.SetParties(context.Issuer, context.Recipient);
        draft.AddLine(description, 1, attribution.AgreedAmount!.Value, 0, context.Tax);
        await invoiceRepository.AddAsync(draft, cancellationToken);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return draft;
        }
        catch (InvoiceSourceConflictException)
        {
            // Another worker documented this obligation first; continue with its committed invoice.
            unitOfWork.DiscardChanges();
            return await reloadCommitted();
        }
    }

    private async Task<Invoice?> IssueDraftAsync(
        Invoice invoice,
        DateTimeOffset dueAtUtc,
        Guid? settlementPaymentId,
        CancellationToken cancellationToken)
    {
        if (invoice.Status != InvoiceStatus.Draft)
        {
            return invoice;
        }

        var invoiceId = invoice.Id;
        var tenantId = invoice.TenantId;
        try
        {
            var result = await issueInvoiceHandler.HandleAsync(
                new IssueInvoiceCommand(tenantId, invoiceId, dueAtUtc, SettlementPaymentTransactionId: settlementPaymentId),
                cancellationToken);
            if (result is null)
            {
                logger.LogError(
                    "Invoice {InvoiceId} for tenant {TenantId} could not be issued; it remains a draft for recovery.",
                    invoiceId,
                    tenantId);
                return null;
            }
        }
        catch (FinancialDocumentConcurrencyException)
        {
            logger.LogInformation(
                "Invoice {InvoiceId} was issued concurrently; continuing with the committed invoice.",
                invoiceId);
        }

        unitOfWork.DiscardChanges();
        return await invoiceRepository.FirstOrDefaultAsync(new InvoiceByTenantAndIdSpecification(tenantId, invoiceId), cancellationToken);
    }

    /// <summary>
    /// Settles the invoice with the payment if it is not settled yet. Returns false when the payment must not be
    /// documented further: its invoice was legitimately voided before the payment surfaced.
    /// </summary>
    private async Task<bool> EnsureSettledAsync(Invoice invoice, PaymentTransaction payment, CancellationToken cancellationToken)
    {
        if (invoice.Status == InvoiceStatus.Void)
        {
            // No silent reopening, duplicate document or refund policy: surface it for operational recovery.
            logger.LogError(
                "Payment {PaymentTransactionId} succeeded after invoice {InvoiceId} for tenant {TenantId} was voided; manual reconciliation is required.",
                payment.Id,
                invoice.Id,
                payment.TenantId);
            return false;
        }

        if (invoice.Status is not (InvoiceStatus.Issued or InvoiceStatus.Overdue) ||
            invoice.SettlementPaymentTransactionId == payment.Id)
        {
            return true;
        }

        var result = await settleInvoiceHandler.HandleAsync(
            new SettleInvoiceCommand(payment.TenantId, invoice.BillingAccountId, payment.Id),
            cancellationToken);
        unitOfWork.DiscardChanges();
        if (result is null)
        {
            logger.LogError(
                "Invoice {InvoiceId} could not be settled by payment {PaymentTransactionId} for tenant {TenantId}.",
                invoice.Id,
                payment.Id,
                payment.TenantId);
        }

        return true;
    }

    private async Task EnsureReceiptAsync(
        PaymentTransaction payment,
        Guid billingAccountId,
        FinancialDocumentIssuanceContextResolver.ResolvedContext context,
        CancellationToken cancellationToken)
    {
        // An existing original receipt is final: replays never regenerate snapshots or allocate another number, even
        // when issuer configuration or the related invoice changed since it was issued.
        var existing = await receiptRepository.FirstOrDefaultAsync(
            new ReceiptByPaymentAndPurposeSpecification(payment.TenantId, payment.Id, ReceiptIssuancePurpose.OriginalVerifiedPayment),
            cancellationToken);
        if (existing is not null)
        {
            return;
        }

        var result = await issueReceiptHandler.HandleAsync(
            new IssueReceiptCommand(payment.TenantId, billingAccountId, payment.Id, context.Issuer, context.Recipient),
            cancellationToken);
        unitOfWork.DiscardChanges();
        if (result is { AlreadyExisted: false })
        {
            logger.LogInformation(
                "Receipt {ReceiptId} was issued for payment {PaymentTransactionId} and tenant {TenantId}.",
                result.ReceiptId,
                payment.Id,
                payment.TenantId);
        }
    }

    private async Task<FinancialDocumentCurrency> LoadCurrencyAsync(Guid currencyId, CancellationToken cancellationToken)
    {
        var currency = await currencyRepository.GetByIdAsync(currencyId, cancellationToken)
            ?? throw new InvalidOperationException($"Currency '{currencyId}' was not found.");
        return FinancialDocumentCurrency.FromReferenceData(currency);
    }
}
