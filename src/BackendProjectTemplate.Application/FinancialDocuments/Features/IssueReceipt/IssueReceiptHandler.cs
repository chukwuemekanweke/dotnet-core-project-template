using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Microsoft.Extensions.Logging;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;

public sealed class IssueReceiptHandler(
    IRepository<Receipt> receiptRepository,
    IRepository<Invoice> invoiceRepository,
    IRepository<BillingAccount> billingAccountRepository,
    IRepository<PaymentTransaction> paymentRepository,
    IRepository<Currency> currencyRepository,
    IRepository<SubscriptionPurchase> subscriptionPurchaseRepository,
    IFinancialDocumentNumberAllocator numberAllocator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<IssueReceiptHandler> logger)
{
    public async Task<IssueReceiptResult?> HandleAsync(IssueReceiptCommand command, CancellationToken cancellationToken)
    {
        var sourceIdentity = command.PaymentTransactionId.ToString("N");
        var receiptSpecification = new ReceiptBySourceSpecification(
            command.TenantId,
            FinancialDocumentSourceType.PaymentTransaction,
            sourceIdentity,
            command.IssuancePurpose);
        var billingAccount = await billingAccountRepository.GetByIdAsync(command.BillingAccountId, cancellationToken);
        if (billingAccount is null)
        {
            logger.LogWarning(
                "Receipt issuance was rejected because billing account {BillingAccountId} was not found for tenant {TenantId}.",
                command.BillingAccountId,
                command.TenantId);
            return null;
        }

        var payment = await paymentRepository.GetByIdAsync(command.PaymentTransactionId, cancellationToken);
        if (payment is null)
        {
            logger.LogWarning(
                "Receipt issuance was rejected because payment transaction {PaymentTransactionId} was not found for tenant {TenantId}.",
                command.PaymentTransactionId,
                command.TenantId);
            return null;
        }

        if (billingAccount.TenantId != command.TenantId || payment.TenantId != command.TenantId)
        {
            logger.LogWarning(
                "Receipt issuance ownership validation failed for tenant {TenantId}, billing account {BillingAccountId}, and payment {PaymentTransactionId}.",
                command.TenantId,
                command.BillingAccountId,
                command.PaymentTransactionId);
            return null;
        }

        SubscriptionPurchase? purchase = null;
        if (payment.PaymentIntent == PaymentIntent.Subscription)
        {
            purchase = await subscriptionPurchaseRepository.FirstOrDefaultAsync(
                new SubscriptionPurchaseByPaymentTransactionSpecification(payment.Id),
                cancellationToken);
        }

        if (!IsAttributableToAccount(billingAccount, payment, purchase))
        {
            logger.LogWarning(
                "Receipt issuance attribution failed for billing account {BillingAccountId}, owner type {OwnerType}, and payment {PaymentTransactionId}.",
                billingAccount.Id,
                billingAccount.OwnerType,
                payment.Id);
            return null;
        }

        var currency = await currencyRepository.GetByIdAsync(payment.CurrencyId, cancellationToken)
            ?? throw new InvalidOperationException($"Currency '{payment.CurrencyId}' was not found.");
        if (!CurrencyMinorUnits.TryGetExponent(currency.CurrencyCode, out var exponent))
        {
            throw new InvalidOperationException($"Currency '{currency.CurrencyCode}' has no configured minor-unit exponent.");
        }

        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, checked((byte)exponent));

        Invoice? invoice = null;
        if (command.RelatedInvoiceId.HasValue)
        {
            invoice = await invoiceRepository.FirstOrDefaultAsync(
                new InvoiceByTenantAndIdSpecification(command.TenantId, command.RelatedInvoiceId.Value),
                cancellationToken);
            if (invoice is null ||
                invoice.BillingAccountId != command.BillingAccountId ||
                invoice.CurrencyId != evidence.CurrencyId)
            {
                logger.LogWarning(
                    "Receipt issuance related-invoice validation failed for invoice {InvoiceId}, billing account {BillingAccountId}, and payment {PaymentTransactionId}.",
                    command.RelatedInvoiceId,
                    command.BillingAccountId,
                    command.PaymentTransactionId);
                return null;
            }
        }

        var existing = await receiptRepository.FirstOrDefaultAsync(receiptSpecification, cancellationToken);
        if (existing is not null)
        {
            return ResolveExisting(existing, command, billingAccount, evidence);
        }

        var issuedAtUtc = timeProvider.GetUtcNow();
        var series = command.NumberSeries ?? issuedAtUtc.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var sequence = await numberAllocator.AllocateAsync(
                command.TenantId,
                FinancialDocumentType.Receipt,
                series,
                cancellationToken);
            invoice?.RecordFullSettlement(evidence);
            var receipt = Receipt.IssueFromVerifiedPayment(
                command.TenantId,
                command.BillingAccountId,
                billingAccount.OwnerType,
                series,
                sequence,
                issuedAtUtc,
                evidence,
                currency.CurrencyCode,
                checked((byte)exponent),
                command.Issuer,
                command.Recipient,
                command.IssuancePurpose,
                command.RelatedInvoiceId,
                command.Description);
            await receiptRepository.AddAsync(receipt, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new IssueReceiptResult(receipt.Id, receipt.PublicNumber, false);
        }
        catch (ReceiptAlreadyIssuedException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            unitOfWork.DiscardChanges();
            var winner = await receiptRepository.FirstOrDefaultAsync(receiptSpecification, cancellationToken)
                ?? throw new ReceiptIssuanceConflictException(
                    "A concurrent receipt was committed but could not be reloaded.",
                    exception);
            return ResolveExisting(winner, command, billingAccount, evidence);
        }
    }

    private static bool IsAttributableToAccount(
        BillingAccount account,
        PaymentTransaction payment,
        SubscriptionPurchase? purchase) =>
        payment.PaymentIntent switch
        {
            PaymentIntent.WalletTopUp =>
                account.OwnerType == BillingAccountOwnerType.Stakeholder &&
                account.StakeholderId == payment.StakeholderId,
            PaymentIntent.Subscription =>
                purchase is not null &&
                purchase.TenantId == account.TenantId &&
                purchase.BillingAccountId == account.Id &&
                purchase.PaymentTransactionId == payment.Id &&
                purchase.InitiatedByStakeholderId == payment.StakeholderId &&
                purchase.ExpectedCurrencyId == payment.CurrencyId,
            _ => false
        };

    private static IssueReceiptResult ResolveExisting(
        Receipt existing,
        IssueReceiptCommand command,
        BillingAccount billingAccount,
        VerifiedSettlementEvidence evidence)
    {
        if (!existing.IsEquivalentTo(
                billingAccount.Id,
                billingAccount.OwnerType,
                evidence,
                command.Issuer,
                command.Recipient,
                command.RelatedInvoiceId,
                command.Description))
        {
            throw new ReceiptIssuanceConflictException(
                "A receipt already exists for the payment and issuance purpose with different immutable details.");
        }

        return new IssueReceiptResult(existing.Id, existing.PublicNumber, true);
    }
}
