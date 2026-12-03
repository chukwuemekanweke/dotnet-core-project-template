using BackendProjectTemplate.Consumer.Notifications;
using BackendProjectTemplate.Consumer.Notifications.Payloads;
using BackendProjectTemplate.Contracts.Commands.Authentication;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Consumer.Authentication;

public sealed class UserCreatedHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IAuthenticationIdentityService identityService,
    IStakeholderReadModelRepository stakeholderReadModelRepository,
    EmailConfirmationOtpSender emailConfirmationOtpSender,
    ICommandSender commandSender,
    IOptions<EmailConfirmationReminderOptions> reminderOptions,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<UserCreatedHandler> logger,
    IRepository<MessageInbox> messageInboxRepository) : BaseMessageHandler<UserCreated>(customTelemetryContext, currentActorAccessor, messageContext, messageInboxRepository, unitOfWork, timeProvider, logger)
{
    public ICurrentActorAccessor CurrentActorAccessor { get; } = currentActorAccessor;

    protected override async Task HandleAsyncInternal(UserCreated message, CancellationToken cancellationToken)
    {
        if (!message.StakeholderId.HasValue)
        {
            throw new CannotProcessMessageNonTransientException("UserCreated must contain a valid stakeholder id.");
        }

        var stakeholder = await stakeholderReadModelRepository.GetByStakeholderIdAsync(message.StakeholderId.Value, cancellationToken);
        if (stakeholder is null)
        {
            throw new CannotProcessMessageNonTransientException(
                $"Unable to process UserCreated because no stakeholder could be found for stakeholder '{message.StakeholderId}'.");
        }

        var user = await identityService.FindByIdAsync(stakeholder.AppUserId);
        if (user is null)
        {
            throw new CannotProcessMessageNonTransientException(
                $"Unable to process UserCreated because no user could be found for stakeholder '{message.StakeholderId}'.");
        }

        if (user.EmailConfirmed)
        {
            // Sign-up paths that confirm the email up front (Google) never publish UserEmailConfirmed,
            // so the welcome email is produced here for them.
            await commandSender.SendAsync(
                NotificationCommandFactory.CreateEmail(
                    stakeholder,
                    NotificationType.AccountCreated,
                    new AccountCreatedPayload(stakeholder.FirstName),
                    message.MessageId),
                cancellationToken);

            logger.LogInformation(
                "Skipping sign-up OTP delivery for stakeholder {StakeholderId} because the email is already confirmed.",
                stakeholder.StakeholderId);

            AddOtpSendSkippedEvent(
                stakeholder.StakeholderId,
                message,
                Clock.GetUtcNow(),
                ObservabilityFailureReasons.AlreadyConfirmed);

            return;
        }

        await ScheduleConfirmationRemindersAsync(stakeholder, message.RequestedAtUtc, cancellationToken);

        var processedAtUtc = Clock.GetUtcNow();
        var sendStatus = await emailConfirmationOtpSender.SendAsync(
            stakeholder,
            message.ExpiresAtUtc,
            cancellationToken);
        if (sendStatus is not EmailConfirmationOtpSendStatus.Sent)
        {
            var failureReason = sendStatus == EmailConfirmationOtpSendStatus.ActiveOtpExists
                ? ObservabilityFailureReasons.ActiveOtpExists
                : ObservabilityFailureReasons.InsufficientOtpLifetime;
            AddOtpSendSkippedEvent(stakeholder.StakeholderId, message, processedAtUtc, failureReason);

            if (sendStatus == EmailConfirmationOtpSendStatus.InsufficientLifetime)
            {
                logger.LogWarning(
                    "Skipping sign-up OTP delivery for stakeholder {StakeholderId} because only {RemainingLifetimeMilliseconds}ms remains.",
                    stakeholder.StakeholderId,
                    (message.ExpiresAtUtc - processedAtUtc).TotalMilliseconds);
            }

            return;
        }

        CustomTelemetryContext.SetProperty(Observability.PropertyNames.Common.StakeholderId, stakeholder.StakeholderId.ToString());
        CustomTelemetryContext.AddCustomEvent(
            Observability.EventNames.Authentication.EmailConfirmationOtpSent,
            ObservabilityEventProperties.Create(
                CurrentActorAccessor,
                stakeholder.StakeholderId,
                additionalProperties: EmailConfirmationOtpTelemetryProperties.Create(
                    message.RequestedAtUtc,
                    message.ExpiresAtUtc,
                    processedAtUtc)));
    }

    protected override IEnumerable<(string Key, string Value)> GetTelemetryParameters(UserCreated message)
    {
        yield break;
    }

    private async Task ScheduleConfirmationRemindersAsync(
        StakeholderReadModel stakeholder,
        DateTimeOffset signedUpAtUtc,
        CancellationToken cancellationToken)
    {
        var schedule = reminderOptions.Value.Schedule;
        for (var index = 0; index < schedule.Length; index++)
        {
            await commandSender.ScheduleSendAsync(
                new SendEmailConfirmationReminderCommand(index + 1)
                {
                    StakeholderId = stakeholder.StakeholderId,
                    TenantId = stakeholder.TenantId
                },
                signedUpAtUtc + schedule[index],
                cancellationToken);
        }
    }

    private void AddOtpSendSkippedEvent(
        Guid stakeholderId,
        UserCreated message,
        DateTimeOffset processedAtUtc,
        string reason)
    {
        CustomTelemetryContext.SetProperty(Observability.PropertyNames.Common.StakeholderId, stakeholderId.ToString());
        CustomTelemetryContext.SetProperty(Observability.PropertyNames.Common.FailureReason, reason);
        CustomTelemetryContext.AddCustomEvent(
            Observability.EventNames.Authentication.EmailConfirmationOtpSendSkipped,
            ObservabilityEventProperties.Create(
                CurrentActorAccessor,
                stakeholderId,
                reason,
                EmailConfirmationOtpTelemetryProperties.Create(
                    message.RequestedAtUtc,
                    message.ExpiresAtUtc,
                    processedAtUtc)));
    }
}
