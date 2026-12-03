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

/// <summary>
/// Tells the affected user that an administrator assigned or removed one of their roles.
/// </summary>
public sealed class AdminRoleChangedHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IStakeholderReadModelRepository stakeholderReadModelRepository,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<AdminRoleChangedHandler> logger,
    IRepository<MessageInbox> messageInboxRepository) : BaseMessageHandler<AdminRoleChanged>(customTelemetryContext, currentActorAccessor, messageContext, messageInboxRepository, unitOfWork, timeProvider, logger)
{
    protected override async Task HandleAsyncInternal(AdminRoleChanged message, CancellationToken cancellationToken)
    {
        if (!message.StakeholderId.HasValue || message.TargetUserId == Guid.Empty)
        {
            throw new CannotProcessMessageNonTransientException("AdminRoleChanged must contain the target stakeholder and user.");
        }

        if (!AdminRoleChangedPayload.IsSupported(message.RoleName, message.ChangeKind))
        {
            throw new CannotProcessMessageNonTransientException(
                $"AdminRoleChanged has an unsupported role '{message.RoleName}' or change '{message.ChangeKind}'.");
        }

        var recipient = await stakeholderReadModelRepository.GetByStakeholderIdAsync(message.StakeholderId.Value, cancellationToken);
        if (recipient is null || recipient.AppUserId != message.TargetUserId || recipient.TenantId != message.TenantId)
        {
            logger.LogWarning(
                "Skipping role change email for event {MessageId} because the stakeholder does not match the target user.",
                message.MessageId);
            return;
        }

        var actor = message.ActorUserId == Guid.Empty
            ? null
            : await stakeholderReadModelRepository.GetByAppUserIdAsync(message.ActorUserId, cancellationToken);
        var actorName = actor is null ? null : $"{actor.FirstName} {actor.LastName}".Trim();

        await commandSender.SendAsync(
            NotificationCommandFactory.CreateEmail(
                recipient,
                NotificationType.AdminRoleChanged,
                new AdminRoleChangedPayload(recipient.FirstName, message.RoleName, message.ChangeKind, actorName),
                message.MessageId),
            cancellationToken);
    }
}
