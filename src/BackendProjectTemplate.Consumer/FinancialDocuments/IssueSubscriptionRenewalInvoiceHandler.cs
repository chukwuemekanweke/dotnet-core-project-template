using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using static BackendProjectTemplate.Consumer.FinancialDocuments.FinancialDocumentMessageFailures;

namespace BackendProjectTemplate.Consumer.FinancialDocuments;

/// <summary>
/// Issues the invoice of a billable renewal obligation when its charging begins (or when reconciliation re-requests
/// it). The renewal was committed before this command, so a missing or foreign renewal is dead-lettered. Non-billable,
/// pre-deadline-column and pre-activation renewals, disabled tenants and obligations that ended unpaid complete without
/// an invoice; duplicate and concurrent requests converge on the one committed invoice.
/// </summary>
public sealed class IssueSubscriptionRenewalInvoiceHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IRepository<SubscriptionRenewal> renewalRepository,
    SubscriptionRenewalInvoiceIssuer renewalInvoiceIssuer,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IRepository<MessageInbox> messageInboxRepository,
    ILogger<IssueSubscriptionRenewalInvoiceHandler> logger) : BaseMessageHandler<IssueSubscriptionRenewalInvoiceCommand>(
        customTelemetryContext,
        currentActorAccessor,
        messageContext,
        messageInboxRepository,
        unitOfWork,
        timeProvider,
        logger)
{
    protected override Task HandleAsyncInternal(
        IssueSubscriptionRenewalInvoiceCommand message,
        CancellationToken cancellationToken) =>
        TranslateAsync(async () =>
        {
            var renewal = await renewalRepository.FirstOrDefaultAsync(
                new SubscriptionRenewalByIdSpecification(message.SubscriptionRenewalId),
                cancellationToken);
            if (renewal is null || renewal.TenantId != message.TenantId)
            {
                throw new CannotProcessMessageNonTransientException(
                    $"Subscription renewal '{message.SubscriptionRenewalId}' was not found for tenant '{message.TenantId}'.");
            }

            await renewalInvoiceIssuer.EnsureIssuedAsync(renewal, null, cancellationToken);
        });
}
