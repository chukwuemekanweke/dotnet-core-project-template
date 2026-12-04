using BackendProjectTemplate.Consumer.Notifications;
using BackendProjectTemplate.Consumer.Notifications.Payloads;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;

namespace BackendProjectTemplate.Consumer.Authentication;

public sealed class UserEmailConfirmedHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IStakeholderReadModelRepository stakeholderReadModelRepository,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<UserEmailConfirmedHandler> logger,
    IRepository<MessageInbox> messageInboxRepository) : BaseMessageHandler<UserEmailConfirmed>(customTelemetryContext, currentActorAccessor, messageContext, messageInboxRepository, unitOfWork, timeProvider, logger)
{
    protected override async Task HandleAsyncInternal(UserEmailConfirmed message, CancellationToken cancellationToken)
    {
        if (!message.StakeholderId.HasValue)
        {
            throw new CannotProcessMessageNonTransientException("UserEmailConfirmed must contain a stakeholder id.");
        }

        var stakeholder = await stakeholderReadModelRepository.GetByStakeholderIdAsync(message.StakeholderId.Value, cancellationToken)
            ?? throw new CannotProcessMessageNonTransientException(
                $"No stakeholder could be found for stakeholder '{message.StakeholderId}'.");

        await commandSender.SendAsync(
            NotificationCommandFactory.CreateEmail(
                stakeholder,
                NotificationType.AccountCreated,
                new AccountCreatedPayload(stakeholder.FirstName),
                message.MessageId),
            cancellationToken);

        CustomTelemetryContext.SetProperty(Observability.PropertyNames.Common.StakeholderId, stakeholder.StakeholderId.ToString());
        logger.LogInformation(
            "Processed user email confirmed event for stakeholder {StakeholderId}.",
            stakeholder.StakeholderId);
    }

    protected override IEnumerable<(string Key, string Value)> GetTelemetryParameters(UserEmailConfirmed message)
    {
        yield break;
    }
}
