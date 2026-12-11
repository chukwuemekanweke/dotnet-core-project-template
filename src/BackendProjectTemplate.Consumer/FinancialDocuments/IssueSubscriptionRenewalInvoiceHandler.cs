using BackendProjectTemplate.Application.FinancialDocuments.Workflows;
using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;

namespace BackendProjectTemplate.Consumer.FinancialDocuments;

public sealed class IssueSubscriptionRenewalInvoiceHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    FinancialDocumentWorkflowService workflow,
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
        workflow.IssueRenewalInvoiceAsync(message.TenantId, message.SubscriptionRenewalId, cancellationToken);
}
