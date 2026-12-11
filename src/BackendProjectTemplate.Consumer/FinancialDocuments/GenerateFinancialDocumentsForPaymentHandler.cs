using BackendProjectTemplate.Application.FinancialDocuments.Workflows;
using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;

namespace BackendProjectTemplate.Consumer.FinancialDocuments;

public sealed class GenerateFinancialDocumentsForPaymentHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    FinancialDocumentWorkflowService workflow,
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
    protected override Task HandleAsyncInternal(
        GenerateFinancialDocumentsForPaymentCommand message,
        CancellationToken cancellationToken) =>
        workflow.ProcessPaymentAsync(message.TenantId, message.PaymentTransactionId, cancellationToken);
}
