using BackendProjectTemplate.Application.FinancialDocuments.Workflows;
using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;

namespace BackendProjectTemplate.Consumer.FinancialDocuments;

public sealed class VoidSubscriptionRenewalInvoiceHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    FinancialDocumentWorkflowService workflow,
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
    protected override Task HandleAsyncInternal(
        VoidSubscriptionRenewalInvoiceCommand message,
        CancellationToken cancellationToken) =>
        workflow.VoidRenewalInvoiceAsync(message.TenantId, message.SubscriptionRenewalId, message.Reason, cancellationToken);
}
