using BackendProjectTemplate.Contracts.Commands.Authentication;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;

namespace BackendProjectTemplate.Consumer.Authentication;

/// <summary>
/// Sends a scheduled confirmation reminder with a fresh code, but only if the email is still unconfirmed
/// when the reminder fires. Each scheduled command is processed once (inbox), and its notification ID is
/// derived from the command so a re-run cannot produce a second email.
/// </summary>
public sealed class SendEmailConfirmationReminderHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IAuthenticationIdentityService identityService,
    IStakeholderReadModelRepository stakeholderReadModelRepository,
    EmailConfirmationOtpSender emailConfirmationOtpSender,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<SendEmailConfirmationReminderHandler> logger,
    IRepository<MessageInbox> messageInboxRepository) : BaseMessageHandler<SendEmailConfirmationReminderCommand>(customTelemetryContext, currentActorAccessor, messageContext, messageInboxRepository, unitOfWork, timeProvider, logger)
{
    protected override async Task HandleAsyncInternal(SendEmailConfirmationReminderCommand message, CancellationToken cancellationToken)
    {
        if (!message.StakeholderId.HasValue)
        {
            throw new CannotProcessMessageNonTransientException("SendEmailConfirmationReminderCommand must contain a stakeholder id.");
        }

        var stakeholder = await stakeholderReadModelRepository.GetByStakeholderIdAsync(message.StakeholderId.Value, cancellationToken);
        if (stakeholder is null || stakeholder.TenantId != message.TenantId)
        {
            logger.LogInformation(
                "Skipping email confirmation reminder {ReminderSequence} because stakeholder {StakeholderId} no longer matches.",
                message.ReminderSequence,
                message.StakeholderId);
            return;
        }

        var user = await identityService.FindByIdAsync(stakeholder.AppUserId);
        if (user is null || user.EmailConfirmed)
        {
            logger.LogInformation(
                "Skipping email confirmation reminder {ReminderSequence} for stakeholder {StakeholderId} because the email is confirmed or the user no longer exists.",
                message.ReminderSequence,
                stakeholder.StakeholderId);
            return;
        }

        var status = await emailConfirmationOtpSender.SendAsync(
            stakeholder,
            Clock.GetUtcNow() + AuthenticationOtpDefaults.EmailConfirmationLifetime,
            cancellationToken,
            NotificationType.EmailConfirmationFollowUp,
            message.MessageId);

        logger.LogInformation(
            "Email confirmation reminder {ReminderSequence} for stakeholder {StakeholderId} finished with {Status}.",
            message.ReminderSequence,
            stakeholder.StakeholderId,
            status);
    }
}
