using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;

public sealed class IssueReceiptHandler(
    IRepository<Receipt> receiptRepository,
    IRepository<Invoice> invoiceRepository,
    VerifiedSettlementEvidenceLoader evidenceLoader,
    IFinancialDocumentNumberAllocator numberAllocator,
    IUnitOfWork unitOfWork,
    IEventPublisher eventPublisher,
    TimeProvider timeProvider,
    ILogger<IssueReceiptHandler> logger)
{
    public async Task<IssueReceiptResult?> HandleAsync(IssueReceiptCommand command, CancellationToken cancellationToken)
    {
        Receipt.EnsureSupportedPurpose(command.IssuancePurpose);
        var series = command.NumberSeries ?? timeProvider.GetUtcNow().Year.ToString(CultureInfo.InvariantCulture);
        FinancialDocumentNumbers.NormalizeSeries(series);

        var loaded = await evidenceLoader.LoadAsync(
            command.TenantId,
            command.BillingAccountId,
            command.PaymentTransactionId,
            cancellationToken);
        if (loaded.Evidence is not { } evidence)
        {
            logger.LogWarning("Receipt issuance was rejected: {Reason}", loaded.RejectionReason);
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
            await eventPublisher.PublishAsync(
                new ReceiptIssued
                {
                    ReceiptId = receipt.Id,
                    PublicNumber = receipt.PublicNumber,
                    PaymentTransactionId = receipt.PaymentTransactionId,
                    BillingAccountId = receipt.BillingAccountId,
                    RelatedInvoiceId = receipt.RelatedInvoiceId,
                    TenantId = receipt.TenantId,
                    OccuredAt = issuedAtUtc
                },
                cancellationToken);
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
        // A receipt issued before its invoice existed keeps no related invoice: receipts are immutable, so a later
        // settlement of that invoice by the same payment must not turn a replay into a conflict.
        var invoice = await FindSettleableInvoiceAsync(evidence, cancellationToken);
        var settledInvoiceId = invoice is not null && invoice.IsSettledBy(evidence) ? invoice.Id : (Guid?)null;
        var acceptableRelatedInvoiceId = existing.RelatedInvoiceId is null ? null : settledInvoiceId;
        if (!existing.IsEquivalentTo(
                evidence,
                command.Issuer,
                command.Recipient,
                command.IssuancePurpose,
                acceptableRelatedInvoiceId))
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
            : evidence.SubscriptionRenewalId is { } renewalId
                ? await invoiceRepository.FirstOrDefaultAsync(
                    new SettleableInvoiceBySubscriptionRenewalSpecification(evidence.TenantId, renewalId),
                    cancellationToken)
                : null;
}
