using BackendProjectTemplate.Consumer.Notifications;
using BackendProjectTemplate.Consumer.Notifications.Payloads;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Authentication.Services;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;

namespace BackendProjectTemplate.Consumer.Authentication;

public sealed class UserPasswordResetCompletedHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IStakeholderReadModelRepository stakeholderReadModelRepository,
    IUserAgentParserService userAgentParserService,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<UserPasswordResetCompletedHandler> logger,
    IRepository<MessageInbox> messageInboxRepository) : BaseMessageHandler<UserPasswordResetCompleted>(customTelemetryContext, currentActorAccessor, messageContext, messageInboxRepository, unitOfWork, timeProvider, logger)
{
    protected override async Task HandleAsyncInternal(UserPasswordResetCompleted message, CancellationToken cancellationToken)
    {
        if (!message.StakeholderId.HasValue)
        {
            throw new CannotProcessMessageNonTransientException("UserPasswordResetCompleted must contain a stakeholder id.");
        }

        var stakeholder = await stakeholderReadModelRepository.GetByStakeholderIdAsync(message.StakeholderId.Value, cancellationToken)
            ?? throw new CannotProcessMessageNonTransientException(
                $"No stakeholder could be found for stakeholder '{message.StakeholderId}'.");

        await commandSender.SendAsync(
            NotificationCommandFactory.CreateEmail(
                stakeholder,
                NotificationType.PasswordResetSuccessful,
                new PasswordResetSuccessfulPayload(
                    stakeholder.FirstName,
                    message.OccuredAt,
                    DeviceDescriptionFormatter.Describe(userAgentParserService.Parse(message.UserAgent), stakeholder.Language)),
                message.MessageId),
            cancellationToken);
    }
}
