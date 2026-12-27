using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.SettleInvoice;
using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using static BackendProjectTemplate.Consumer.FinancialDocuments.FinancialDocumentMessageFailures;

namespace BackendProjectTemplate.Consumer.FinancialDocuments;

/// <summary>
/// Documents a committed successful payment: the initial purchase invoice (issued and settled atomically) and receipt,
/// the renewal invoice settlement and receipt, or the wallet funding receipt. The command is only produced after the
/// payment (and, for wallets, the credit) committed, so a missing payment, an unexpected status, an unattributable
/// source or a missing credit is an inconsistency and is dead-lettered. Each document step commits on its own and none
/// can roll back the payment, wallet credit or subscription operation; a replay re-checks committed state and resumes.
/// </summary>
public sealed class GenerateFinancialDocumentsForPaymentHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IRepository<PaymentTransaction> paymentRepository,
    IRepository<BillingAccount> billingAccountRepository,
    IRepository<SubscriptionPurchase> purchaseRepository,
    IRepository<SubscriptionRenewal> renewalRepository,
    IRepository<Invoice> invoiceRepository,
    IRepository<Receipt> receiptRepository,
    FinancialDocumentIssuanceContextResolver contextResolver,
    VerifiedSettlementEvidenceLoader evidenceLoader,
    InvoiceDraftIssuer draftIssuer,
    SubscriptionRenewalInvoiceIssuer renewalInvoiceIssuer,
    SettleInvoiceHandler settleInvoiceHandler,
    IssueReceiptHandler issueReceiptHandler,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IRepository<MessageInbox> messageInboxRepository,
    ILogger<GenerateFinancialDocumentsForPaymentHandler> logger) : BaseMessageHandler<GenerateFinancialDocumentsForPaymentCommand>(
        customTelemetryContext,
        currentActorAccessor,
        messageContext,
        messageInboxRepository,
        unitOfWork,
        timeProvider,
        logger)
{
    private readonly IUnitOfWork _unitOfWork = unitOfWork;

    protected override Task HandleAsyncInternal(
        GenerateFinancialDocumentsForPaymentCommand message,
        CancellationToken cancellationToken) =>
        TranslateAsync(async () =>
        {
            var payment = await paymentRepository.FirstOrDefaultAsync(
                new PaymentTransactionByTenantAndIdSpecification(message.TenantId, message.PaymentTransactionId),
                cancellationToken)
                ?? throw new CannotProcessMessageNonTransientException(
                    $"Payment transaction '{message.PaymentTransactionId}' was not found for tenant '{message.TenantId}'.");
            if (!RequiresDocuments(payment))
            {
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
                    throw new CannotProcessMessageNonTransientException(
                        $"Unsupported payment intent '{payment.PaymentIntent}' for payment transaction '{payment.Id}' in tenant '{payment.TenantId}'.");
            }
        });

    /// <summary>
    /// Only a succeeded payment with a server-recorded completion is documented. An underpaid wallet top-up is credited
    /// with what was collected but is never receipted as a full payment (a documented exclusion). Every other state
    /// cannot legitimately carry this command, because it is sent only after a successful outcome committed.
    /// </summary>
    private static bool RequiresDocuments(PaymentTransaction payment) =>
        payment.PaymentStatus switch
        {
            PaymentStatus.Succeeded when payment.CompletedAtUtc.HasValue => true,
            PaymentStatus.Succeeded => throw new CannotProcessMessageNonTransientException(
                $"Payment transaction '{payment.Id}' for tenant '{payment.TenantId}' succeeded without a completion timestamp."),
            PaymentStatus.Underpaid when payment.PaymentIntent == PaymentIntent.WalletTopUp => false,
            _ => throw new CannotProcessMessageNonTransientException(
                $"Payment transaction '{payment.Id}' for tenant '{payment.TenantId}' is {payment.PaymentStatus} ({payment.PaymentIntent}); only succeeded payments are documented.")
        };

    private async Task ProcessWalletPaymentAsync(PaymentTransaction payment, CancellationToken cancellationToken)
    {
        var billingAccount = await billingAccountRepository.FirstOrDefaultAsync(
            new BillingAccountByOwnerSpecification(payment.TenantId, BillingAccountOwnerType.Stakeholder, payment.StakeholderId),
            cancellationToken)
            ?? throw new CannotProcessMessageNonTransientException(
                $"Wallet payment transaction '{payment.Id}' for tenant '{payment.TenantId}' has no stakeholder billing account for stakeholder '{payment.StakeholderId}'.");
        var resolution = await contextResolver.ResolveAsync(
            payment.TenantId,
            billingAccount.Id,
            payment.StakeholderId,
            payment.CreatedAtUtc,
            cancellationToken);
        if (resolution.Context is not { } context)
        {
            return;
        }

        // The credit commits in the same transaction as this command, so a missing or mismatched credit is an
        // invariant violation, not a timing issue.
        var evidence = await RequireEvidenceAsync(payment, billingAccount.Id, cancellationToken);
        await EnsureReceiptAsync(evidence, context, cancellationToken);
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
            throw new CannotProcessMessageNonTransientException(
                $"Subscription payment transaction '{payment.Id}' for tenant '{payment.TenantId}' cannot be attributed to a subscription purchase or renewal in that tenant.");
        }

        await ProcessRenewalPaymentAsync(payment, renewal, cancellationToken);
    }

    private async Task ProcessInitialPurchaseAsync(
        PaymentTransaction payment,
        SubscriptionPurchase purchase,
        CancellationToken cancellationToken)
    {
        var resolution = await contextResolver.ResolveAsync(
            payment.TenantId,
            purchase.BillingAccountId,
            payment.StakeholderId,
            payment.CreatedAtUtc,
            cancellationToken);
        if (resolution.Context is not { } context)
        {
            return;
        }

        // The original payment expiry is the invoice due date; no other instant may stand in for it.
        var dueAtUtc = payment.ExpiresAtUtc
            ?? throw new CannotProcessMessageNonTransientException(
                $"Initial purchase payment transaction '{payment.Id}' for tenant '{payment.TenantId}' has no expiry to use as its invoice due date.");
        var evidence = await RequireEvidenceAsync(payment, purchase.BillingAccountId, cancellationToken);
        var invoice = await invoiceRepository.FirstOrDefaultAsync(
            new InvoiceBySubscriptionPurchaseSpecification(payment.TenantId, purchase.Id),
            cancellationToken);
        if (invoice is null)
        {
            var currency = await draftIssuer.LoadCurrencyAsync(payment.CurrencyId, cancellationToken);
            var attribution = InvoiceSourceAttribution.ForSubscriptionPurchase(context.BillingAccount, purchase, payment, currency);

            // States what was bought and paid for, never that the subscription was activated.
            invoice = await draftIssuer.CreateDraftAsync(
                attribution,
                currency,
                context,
                $"Subscription plan {purchase.PlanCode} ({purchase.BillingInterval})",
                new InvoiceBySubscriptionPurchaseSpecification(payment.TenantId, purchase.Id),
                cancellationToken);
        }

        // The purchase is already paid, so its invoice is issued and settled atomically, keeping the original expiry as
        // its due date even when processed after it.
        invoice = await draftIssuer.IssueAsync(invoice, dueAtUtc, payment.Id, cancellationToken);
        await EnsureSettledByAsync(invoice, evidence, cancellationToken);
        await EnsureReceiptAsync(evidence, context, cancellationToken);
    }

    private async Task ProcessRenewalPaymentAsync(
        PaymentTransaction payment,
        SubscriptionRenewal renewal,
        CancellationToken cancellationToken)
    {
        // Every document of a renewal is eligible from the renewal's creation, so an obligation is documented entirely
        // or not at all regardless of when its individual attempts were made.
        var resolution = await contextResolver.ResolveAsync(
            payment.TenantId,
            renewal.BillingAccountId,
            payment.StakeholderId,
            renewal.CreatedAtUtc,
            cancellationToken);
        if (resolution.Context is not { } context)
        {
            return;
        }

        var evidence = await RequireEvidenceAsync(payment, renewal.BillingAccountId, cancellationToken);
        if (await renewalInvoiceIssuer.EnsureIssuedAsync(renewal, payment.Id, cancellationToken) is { } invoice)
        {
            await EnsureSettledByAsync(invoice, evidence, cancellationToken);
        }

        await EnsureReceiptAsync(evidence, context, cancellationToken);
    }

    private async Task<VerifiedSettlementEvidence> RequireEvidenceAsync(
        PaymentTransaction payment,
        Guid billingAccountId,
        CancellationToken cancellationToken)
    {
        var loaded = await evidenceLoader.LoadAsync(payment.TenantId, billingAccountId, payment.Id, cancellationToken);
        return loaded.Evidence ?? throw new CannotProcessMessageNonTransientException(loaded.RejectionReason!);
    }

    /// <summary>
    /// Confirms the invoice ends up paid by exactly this payment. A paid invoice settled by another payment, a voided
    /// invoice (a payment that surfaced after the obligation was retired) or a settlement that cannot be confirmed are
    /// dead-lettered for investigation: nothing is reopened, duplicated or refunded automatically.
    /// </summary>
    private async Task EnsureSettledByAsync(
        Invoice invoice,
        VerifiedSettlementEvidence evidence,
        CancellationToken cancellationToken)
    {
        switch (invoice.Status)
        {
            case InvoiceStatus.Paid:
                EnsurePaidBy(invoice, evidence);
                return;
            case InvoiceStatus.Void:
                throw new CannotProcessMessageNonTransientException(
                    $"Payment transaction '{evidence.PaymentTransactionId}' succeeded after invoice '{invoice.Id}' for tenant '{evidence.TenantId}' was voided; manual reconciliation is required.");
            case InvoiceStatus.Issued:
            case InvoiceStatus.Overdue:
                await settleInvoiceHandler.HandleAsync(
                    new SettleInvoiceCommand(evidence.TenantId, invoice.BillingAccountId, evidence.PaymentTransactionId),
                    cancellationToken);

                // Whatever the handler reported (including null when a concurrent worker already settled it), only
                // the committed invoice decides the outcome.
                _unitOfWork.DiscardChanges();
                var committed = await invoiceRepository.FirstOrDefaultAsync(
                    new InvoiceByTenantAndIdSpecification(evidence.TenantId, invoice.Id),
                    cancellationToken);
                if (committed is { Status: InvoiceStatus.Paid })
                {
                    EnsurePaidBy(committed, evidence);
                    return;
                }

                throw new CannotProcessMessageNonTransientException(
                    $"Invoice '{invoice.Id}' for tenant '{evidence.TenantId}' could not be settled by payment transaction '{evidence.PaymentTransactionId}'; it is {committed?.Status.ToString() ?? "missing"}.");
            default:
                throw new CannotProcessMessageNonTransientException(
                    $"Invoice '{invoice.Id}' for tenant '{evidence.TenantId}' is {invoice.Status} and cannot be settled by payment transaction '{evidence.PaymentTransactionId}'.");
        }
    }

    private static void EnsurePaidBy(Invoice invoice, VerifiedSettlementEvidence evidence)
    {
        if (invoice.SettlementPaymentTransactionId != evidence.PaymentTransactionId)
        {
            throw new CannotProcessMessageNonTransientException(
                $"Invoice '{invoice.Id}' for tenant '{evidence.TenantId}' was settled by payment transaction '{invoice.SettlementPaymentTransactionId}', not by '{evidence.PaymentTransactionId}'.");
        }
    }

    /// <summary>
    /// Issues the original receipt, or confirms the committed one. An existing receipt is final: it is never
    /// regenerated, renumbered or re-snapshotted, so issuer configuration that changed since (or between two
    /// concurrent workers) is not a conflict. Its financial facts must still match this payment.
    /// </summary>
    private async Task EnsureReceiptAsync(
        VerifiedSettlementEvidence evidence,
        FinancialDocumentIssuanceContextResolver.ResolvedContext context,
        CancellationToken cancellationToken)
    {
        if (await FindOriginalReceiptAsync(evidence, cancellationToken) is { } existing)
        {
            EnsureReceiptMatches(existing, evidence);
            return;
        }

        IssueReceiptResult? result;
        try
        {
            result = await issueReceiptHandler.HandleAsync(
                new IssueReceiptCommand(
                    evidence.TenantId,
                    evidence.BillingAccountId,
                    evidence.PaymentTransactionId,
                    context.Issuer,
                    context.Recipient),
                cancellationToken);
        }
        catch (ReceiptIssuanceConflictException)
        {
            // A concurrent worker committed the receipt with other snapshots (for example after an issuer change);
            // accept it if its financial facts match. No committed receipt means the conflict is retried.
            _unitOfWork.DiscardChanges();
            var winner = await FindOriginalReceiptAsync(evidence, cancellationToken);
            if (winner is null)
            {
                throw;
            }

            EnsureReceiptMatches(winner, evidence);
            return;
        }

        _unitOfWork.DiscardChanges();
        if (result is null)
        {
            throw new CannotProcessMessageNonTransientException(
                $"The receipt for payment transaction '{evidence.PaymentTransactionId}' in tenant '{evidence.TenantId}' could not be issued because its settlement evidence was rejected.");
        }
    }

    private Task<Receipt?> FindOriginalReceiptAsync(VerifiedSettlementEvidence evidence, CancellationToken cancellationToken) =>
        receiptRepository.FirstOrDefaultAsync(
            new ReceiptByPaymentAndPurposeSpecification(
                evidence.TenantId,
                evidence.PaymentTransactionId,
                ReceiptIssuancePurpose.OriginalVerifiedPayment),
            cancellationToken);

    private static void EnsureReceiptMatches(Receipt receipt, VerifiedSettlementEvidence evidence)
    {
        if (receipt.BillingAccountId != evidence.BillingAccountId ||
            receipt.CurrencyId != evidence.CurrencyId ||
            receipt.AmountReceived != evidence.Amount ||
            receipt.VerifiedPaymentAtUtc != evidence.VerifiedAtUtc)
        {
            throw new CannotProcessMessageNonTransientException(
                $"Receipt '{receipt.Id}' for payment transaction '{evidence.PaymentTransactionId}' in tenant '{evidence.TenantId}' does not match the payment's verified settlement evidence.");
        }
    }
}
