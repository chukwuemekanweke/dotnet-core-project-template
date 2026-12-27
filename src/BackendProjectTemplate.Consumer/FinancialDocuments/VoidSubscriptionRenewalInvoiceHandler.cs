using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using static BackendProjectTemplate.Consumer.FinancialDocuments.FinancialDocumentMessageFailures;

namespace BackendProjectTemplate.Consumer.FinancialDocuments;

/// <summary>
/// Voids a renewal's unpaid invoice once the obligation is conclusively extinguished (exhausted or cancelled with no
/// succeeded or unresolved attempt). A missing or foreign renewal is dead-lettered. A request that arrives while an
/// attempt is unresolved, or after a payment succeeded, is stale and completes without voiding: the attempt's terminal
/// failure re-sends the void and reconciliation re-checks extinguished renewals. No invoice, an already void invoice
/// and a paid invoice (never voided) are also normal completions.
/// </summary>
public sealed class VoidSubscriptionRenewalInvoiceHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IRepository<SubscriptionRenewal> renewalRepository,
    IRepository<Invoice> invoiceRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IRepository<MessageInbox> messageInboxRepository,
    ILogger<VoidSubscriptionRenewalInvoiceHandler> logger) : BaseMessageHandler<VoidSubscriptionRenewalInvoiceCommand>(
        customTelemetryContext,
        currentActorAccessor,
        messageContext,
        messageInboxRepository,
        unitOfWork,
        timeProvider,
        logger)
{
    private readonly IUnitOfWork _unitOfWork = unitOfWork;

    public const string RenewalWorkflowActor = "system:subscription-renewal";

    protected override Task HandleAsyncInternal(
        VoidSubscriptionRenewalInvoiceCommand message,
        CancellationToken cancellationToken) =>
        TranslateAsync(async () =>
        {
            var renewal = await LoadRenewalAsync(message, cancellationToken);
            if (!renewal.IsObligationExtinguished)
            {
                return;
            }

            var invoice = await invoiceRepository.FirstOrDefaultAsync(
                new InvoiceBySubscriptionRenewalSpecification(message.TenantId, renewal.Id),
                cancellationToken);
            if (invoice is null || invoice.Status is InvoiceStatus.Void or InvoiceStatus.Paid)
            {
                return;
            }

            invoice.Void(message.Reason, RenewalWorkflowActor, Clock.GetUtcNow());
            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is FinancialDocumentConcurrencyException or FinancialDocumentImmutabilityException)
            {
                // A concurrent settlement, void or attempt won. Re-decide from committed state: void or paid is final,
                // and a renewal that is no longer extinguished makes this request stale. Anything else is retried or
                // dead-lettered with the original failure.
                _unitOfWork.DiscardChanges();
                var committedInvoice = await invoiceRepository.FirstOrDefaultAsync(
                    new InvoiceByTenantAndIdSpecification(message.TenantId, invoice.Id),
                    cancellationToken);
                if (committedInvoice is { Status: InvoiceStatus.Void or InvoiceStatus.Paid } ||
                    !(await LoadRenewalAsync(message, cancellationToken)).IsObligationExtinguished)
                {
                    return;
                }

                throw;
            }
        });

    private async Task<SubscriptionRenewal> LoadRenewalAsync(
        VoidSubscriptionRenewalInvoiceCommand message,
        CancellationToken cancellationToken)
    {
        var renewal = await renewalRepository.FirstOrDefaultAsync(
            new SubscriptionRenewalByIdSpecification(message.SubscriptionRenewalId),
            cancellationToken);
        return renewal is not null && renewal.TenantId == message.TenantId
            ? renewal
            : throw new CannotProcessMessageNonTransientException(
                $"Subscription renewal '{message.SubscriptionRenewalId}' was not found for tenant '{message.TenantId}'.");
    }
}
