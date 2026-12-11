using BackendProjectTemplate.Application.FinancialDocuments.Sources;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;

public sealed class IssueInvoiceHandler(
    IRepository<Invoice> invoiceRepository,
    InvoiceSourceVerifier sourceVerifier,
    VerifiedSettlementEvidenceLoader evidenceLoader,
    IFinancialDocumentNumberAllocator numberAllocator,
    IUnitOfWork unitOfWork,
    IEventPublisher eventPublisher,
    TimeProvider timeProvider,
    ILogger<IssueInvoiceHandler> logger)
{
    public async Task<IssueInvoiceResult?> HandleAsync(IssueInvoiceCommand command, CancellationToken cancellationToken)
    {
        var invoice = await invoiceRepository.FirstOrDefaultAsync(
            new InvoiceByTenantAndIdSpecification(command.TenantId, command.InvoiceId),
            cancellationToken);
        if (invoice is null)
        {
            logger.LogWarning(
                "Invoice issuance was rejected because invoice {InvoiceId} was not found for tenant {TenantId}.",
                command.InvoiceId,
                command.TenantId);
            return null;
        }

        var verification = await sourceVerifier.VerifyAsync(InvoiceSourceRequest.For(invoice), cancellationToken);
        if (!verification.Succeeded)
        {
            logger.LogWarning(
                "Invoice issuance was rejected because invoice {InvoiceId} source verification failed with {Failure}.",
                invoice.Id,
                verification.Failure);
            return null;
        }

        VerifiedSettlementEvidence? settlement = null;
        if (command.SettlementPaymentTransactionId is { } settlementPaymentId)
        {
            settlement = await evidenceLoader.LoadAsync(
                invoice.TenantId,
                invoice.BillingAccountId,
                settlementPaymentId,
                cancellationToken);
            if (settlement is null)
            {
                logger.LogWarning(
                    "Settled issuance of invoice {InvoiceId} was rejected because payment {PaymentTransactionId} is not verified settlement evidence.",
                    invoice.Id,
                    settlementPaymentId);
                return null;
            }
        }

        var issuedAtUtc = timeProvider.GetUtcNow();
        var series = command.NumberSeries ?? issuedAtUtc.Year.ToString(CultureInfo.InvariantCulture);

        // Every source, currency, settlement and draft invariant is proven before a number is allocated.
        invoice.EnsureIssuable(verification.Attribution!, verification.Currency!, issuedAtUtc, command.DueAtUtc, settlement);
        FinancialDocumentNumbers.NormalizeSeries(series);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var sequence = await numberAllocator.AllocateAsync(
                command.TenantId,
                FinancialDocumentType.Invoice,
                series,
                cancellationToken);
            invoice.Issue(
                verification.Attribution!,
                verification.Currency!,
                series,
                sequence,
                issuedAtUtc,
                command.DueAtUtc,
                settlement);
            await eventPublisher.PublishAsync(
                new InvoiceIssued
                {
                    InvoiceId = invoice.Id,
                    PublicNumber = invoice.PublicNumber!,
                    SourceType = (int)invoice.SourceType,
                    SourceId = invoice.SubscriptionPurchaseId ?? invoice.SubscriptionRenewalId ?? Guid.Empty,
                    BillingAccountId = invoice.BillingAccountId,
                    SettledByPaymentTransactionId = settlement?.PaymentTransactionId,
                    TenantId = invoice.TenantId,
                    OccuredAt = issuedAtUtc
                },
                cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            // Issuance and settlement are separate lifecycle transitions, but they commit together: an already-paid
            // obligation can never be left behind as an issued, unpaid (possibly past-due) invoice.
            if (settlement is not null)
            {
                invoice.RecordFullSettlement(settlement, issuedAtUtc);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }
        catch
        {
            // The number, issuance, settlement and outbox event disappear together.
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }

        await transaction.CommitAsync(cancellationToken);
        return new IssueInvoiceResult(invoice.Id, invoice.PublicNumber!);
    }
}
