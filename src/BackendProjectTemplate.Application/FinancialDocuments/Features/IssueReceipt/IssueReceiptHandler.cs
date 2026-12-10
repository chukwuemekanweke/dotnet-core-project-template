using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Microsoft.Extensions.Logging;
using System.Globalization;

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
        Receipt.EnsureSupportedPurpose(command.IssuancePurpose);
        var series = command.NumberSeries ?? timeProvider.GetUtcNow().Year.ToString(CultureInfo.InvariantCulture);
        FinancialDocumentNumbers.NormalizeSeries(series);

        var evidence = await LoadEvidenceAsync(command, cancellationToken);
        if (evidence is null)
        {
            return null;
        }

        var existing = await FindOriginalReceiptAsync(command, cancellationToken);
        if (existing is not null)
        {
            return await ResolveExistingAsync(existing, command, evidence, cancellationToken);
        }

        try
        {
            return await IssueNewAsync(command, evidence, series, cancellationToken);
        }
        catch (Exception exception) when (exception is ReceiptAlreadyIssuedException
                                              or InvoiceSettlementConflictException
                                              or FinancialDocumentConcurrencyException)
        {
            // The failed transaction was rolled back and disposed inside IssueNewAsync; drop the rejected tracked
            // state and decide from committed records only.
            unitOfWork.DiscardChanges();
            return await ReconcileAfterConflictAsync(command, evidence, exception, cancellationToken);
        }
    }

    private async Task<VerifiedSettlementEvidence?> LoadEvidenceAsync(
        IssueReceiptCommand command,
        CancellationToken cancellationToken)
    {
        var billingAccount = await billingAccountRepository.FirstOrDefaultAsync(
            new BillingAccountByTenantAndIdSpecification(command.TenantId, command.BillingAccountId),
            cancellationToken);
        var payment = await paymentRepository.FirstOrDefaultAsync(
            new PaymentTransactionByTenantAndIdSpecification(command.TenantId, command.PaymentTransactionId),
            cancellationToken);
        if (billingAccount is null || payment is null)
        {
            logger.LogWarning(
                "Receipt issuance was rejected because billing account {BillingAccountId} or payment {PaymentTransactionId} was not found for tenant {TenantId}.",
                command.BillingAccountId,
                command.PaymentTransactionId,
                command.TenantId);
            return null;
        }

        var purchase = payment.PaymentIntent == PaymentIntent.Subscription
            ? await subscriptionPurchaseRepository.FirstOrDefaultAsync(
                new SubscriptionPurchaseByTenantAndPaymentSpecification(command.TenantId, payment.Id),
                cancellationToken)
            : null;
        var currencyRecord = await currencyRepository.GetByIdAsync(payment.CurrencyId, cancellationToken)
            ?? throw new InvalidOperationException($"Currency '{payment.CurrencyId}' was not found.");

        try
        {
            return VerifiedSettlementEvidence.FromSucceededPayment(
                payment,
                FinancialDocumentCurrency.FromReferenceData(currencyRecord),
                billingAccount,
                purchase);
        }
        catch (AggregateStateException exception)
        {
            logger.LogWarning(
                "Receipt issuance was rejected for billing account {BillingAccountId} and payment {PaymentTransactionId}: {Reason}",
                billingAccount.Id,
                payment.Id,
                exception.Message);
            return null;
        }
    }

    private async Task<IssueReceiptResult> IssueNewAsync(
        IssueReceiptCommand command,
        VerifiedSettlementEvidence evidence,
        string series,
        CancellationToken cancellationToken)
    {
        var issuedAtUtc = timeProvider.GetUtcNow();
        var invoice = await FindSettleableInvoiceAsync(evidence, cancellationToken);

        // Validate everything that does not need a number before one is allocated.
        invoice?.EnsureSettleableBy(evidence, issuedAtUtc);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        Receipt receipt;
        try
        {
            var sequence = await numberAllocator.AllocateAsync(
                command.TenantId,
                FinancialDocumentType.Receipt,
                series,
                cancellationToken);
            invoice?.RecordFullSettlement(evidence, issuedAtUtc);
            receipt = Receipt.IssueForVerifiedPayment(
                evidence,
                series,
                sequence,
                issuedAtUtc,
                command.Issuer,
                command.Recipient,
                command.IssuancePurpose,
                invoice);
            await receiptRepository.AddAsync(receipt, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Roll back before any reload so the number, settlement and receipt all disappear together.
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }

        await transaction.CommitAsync(cancellationToken);
        return new IssueReceiptResult(receipt.Id, receipt.PublicNumber, false);
    }

    private async Task<IssueReceiptResult> ReconcileAfterConflictAsync(
        IssueReceiptCommand command,
        VerifiedSettlementEvidence evidence,
        Exception conflict,
        CancellationToken cancellationToken)
    {
        var winner = await FindOriginalReceiptAsync(command, cancellationToken);
        if (winner is not null)
        {
            return await ResolveExistingAsync(winner, command, evidence, cancellationToken);
        }

        var invoice = await FindSettleableInvoiceAsync(evidence, cancellationToken);
        if (invoice is { Status: InvoiceStatus.Paid } && !invoice.IsSettledBy(evidence))
        {
            throw new InvoiceSettlementConflictException(
                $"Invoice '{invoice.Id}' was settled by another payment.",
                conflict);
        }

        logger.LogWarning(
            "Receipt issuance for payment {PaymentTransactionId} lost a concurrent update without a committed receipt.",
            evidence.PaymentTransactionId);
        throw new ReceiptIssuanceConflictException(
            "The related invoice changed concurrently and no receipt was committed; retry the request.",
            conflict);
    }

    private async Task<IssueReceiptResult> ResolveExistingAsync(
        Receipt existing,
        IssueReceiptCommand command,
        VerifiedSettlementEvidence evidence,
        CancellationToken cancellationToken)
    {
        var invoice = await FindSettleableInvoiceAsync(evidence, cancellationToken);
        var expectedRelatedInvoiceId = invoice is not null && invoice.IsSettledBy(evidence) ? invoice.Id : (Guid?)null;
        if (!existing.IsEquivalentTo(
                evidence,
                command.Issuer,
                command.Recipient,
                command.IssuancePurpose,
                expectedRelatedInvoiceId))
        {
            throw new ReceiptIssuanceConflictException(
                "The original receipt for this payment already exists with different immutable details.");
        }

        return new IssueReceiptResult(existing.Id, existing.PublicNumber, true);
    }

    private Task<Receipt?> FindOriginalReceiptAsync(IssueReceiptCommand command, CancellationToken cancellationToken) =>
        receiptRepository.FirstOrDefaultAsync(
            new ReceiptByPaymentAndPurposeSpecification(command.TenantId, command.PaymentTransactionId, command.IssuancePurpose),
            cancellationToken);

    private async Task<Invoice?> FindSettleableInvoiceAsync(
        VerifiedSettlementEvidence evidence,
        CancellationToken cancellationToken) =>
        evidence.SubscriptionPurchaseId is { } purchaseId
            ? await invoiceRepository.FirstOrDefaultAsync(
                new SettleableInvoiceBySubscriptionPurchaseSpecification(evidence.TenantId, purchaseId),
                cancellationToken)
            : null;
}
