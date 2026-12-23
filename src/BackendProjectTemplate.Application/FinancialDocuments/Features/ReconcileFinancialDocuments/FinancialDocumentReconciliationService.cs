using BackendProjectTemplate.Contracts.Commands;
using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.ReconcileFinancialDocuments;

/// <summary>
/// Re-requests incomplete automatic documents (interrupted processing, dead-lettered messages, or configuration that was
/// invalid and has since been corrected) through the same idempotent outbox commands the workflows use. Only operations
/// inside a bounded look-back window and at or after the activation boundary are considered, so this never backfills
/// historical operations.
/// <para>
/// Every re-request is recorded in the same transaction as its outbox command. An operation is not re-requested while
/// its last request may still be in flight (<see cref="FinancialDocumentReconciliationPolicy.RecheckDelay"/>), and
/// after <see cref="FinancialDocumentReconciliationPolicy.MaxRequests"/> requests it is suppressed so a permanently
/// failing operation stops producing commands and dead letters. Skipped operations never occupy a batch, so later
/// eligible operations keep progressing.
/// </para>
/// </summary>
public sealed class FinancialDocumentReconciliationService(
    IFinancialDocumentReconciliationReadModelRepository readModelRepository,
    IRepository<FinancialDocumentReconciliationRequest> requestRepository,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    IOptions<FinancialDocumentIssuanceOptions> projectOptions,
    TimeProvider timeProvider,
    ILogger<FinancialDocumentReconciliationService> logger)
{
    public const string ExtinguishedRenewalVoidReason = "The renewal obligation was extinguished without payment.";

    public async Task<FinancialDocumentReconciliationResult> HandleAsync(
        FinancialDocumentReconciliationPolicy policy,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var options = projectOptions.Value;
        var query = new FinancialDocumentReconciliationQuery(
            new FinancialDocumentActivationBoundary(options.Enabled ? options.AutomaticIssuanceStartsAtUtc : null),
            now - policy.LookBack,
            now - policy.SettleDelay,
            now,
            now - policy.RecheckDelay,
            policy.MaxRequests,
            policy.BatchSize);

        var payments = await readModelRepository.ListPaymentsAwaitingDocumentsAsync(query, cancellationToken);
        var renewals = await readModelRepository.ListRenewalsAwaitingInvoicesAsync(query, cancellationToken);
        var voids = await readModelRepository.ListRenewalsAwaitingVoidAsync(query, cancellationToken);

        await RequestAsync(
            FinancialDocumentReconciliationOperation.PaymentDocuments,
            payments,
            candidate => new GenerateFinancialDocumentsForPaymentCommand(candidate.SourceId) { TenantId = candidate.TenantId },
            policy,
            now,
            cancellationToken);
        await RequestAsync(
            FinancialDocumentReconciliationOperation.RenewalInvoice,
            renewals,
            candidate => new IssueSubscriptionRenewalInvoiceCommand(candidate.SourceId) { TenantId = candidate.TenantId },
            policy,
            now,
            cancellationToken);
        await RequestAsync(
            FinancialDocumentReconciliationOperation.RenewalVoid,
            voids,
            candidate => new VoidSubscriptionRenewalInvoiceCommand(candidate.SourceId, ExtinguishedRenewalVoidReason)
            {
                TenantId = candidate.TenantId
            },
            policy,
            now,
            cancellationToken);

        var result = new FinancialDocumentReconciliationResult(payments.Count, renewals.Count, voids.Count);
        if (result.Total > 0)
        {
            // The request records and their outbox commands commit together.
            await unitOfWork.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "Financial-document reconciliation re-requested {PaymentCount} payments, {RenewalInvoiceCount} renewal invoices and {RenewalVoidCount} renewal voids.",
                result.Payments,
                result.RenewalInvoices,
                result.RenewalVoids);
        }

        return result;
    }

    private async Task RequestAsync<TCommand>(
        FinancialDocumentReconciliationOperation operation,
        IReadOnlyList<FinancialDocumentReconciliationCandidate> candidates,
        Func<FinancialDocumentReconciliationCandidate, TCommand> createCommand,
        FinancialDocumentReconciliationPolicy policy,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        where TCommand : BaseCommand
    {
        if (candidates.Count == 0)
        {
            return;
        }

        var existing = (await requestRepository.ListAsync(
                new FinancialDocumentReconciliationRequestsBySourceSpecification(
                    operation,
                    [.. candidates.Select(candidate => candidate.SourceId)]),
                cancellationToken))
            .ToDictionary(request => request.SourceId);

        foreach (var candidate in candidates)
        {
            var command = createCommand(candidate);
            if (existing.TryGetValue(candidate.SourceId, out var request))
            {
                request.RecordRequest(command.MessageId, now);
                requestRepository.Update(request);
            }
            else
            {
                request = FinancialDocumentReconciliationRequest.Create(
                    candidate.TenantId,
                    operation,
                    candidate.SourceId,
                    command.MessageId,
                    now);
                await requestRepository.AddAsync(request, cancellationToken);
            }

            // Each re-request gets a fresh message id, so a corrected operation is never blocked by an earlier inbox
            // entry; the document consumers are idempotent on the source itself.
            await commandSender.SendAsync(command, cancellationToken);

            if (request.RequestCount >= policy.MaxRequests)
            {
                logger.LogWarning(
                    "Financial-document reconciliation sent the last of {MaxRequests} {Operation} requests for source {SourceId} in tenant {TenantId}; it will not be re-requested until its reconciliation request is reset.",
                    policy.MaxRequests,
                    operation,
                    candidate.SourceId,
                    candidate.TenantId);
            }
        }
    }
}
