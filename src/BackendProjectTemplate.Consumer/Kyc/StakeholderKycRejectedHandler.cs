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

namespace BackendProjectTemplate.Consumer.Kyc;

/// <summary>
/// Sends the identity-verification-rejected email, at most once per verification attempt.
/// </summary>
public sealed class StakeholderKycRejectedHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IStakeholderReadModelRepository stakeholderReadModelRepository,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<StakeholderKycRejectedHandler> logger,
    IRepository<MessageInbox> messageInboxRepository) : BaseMessageHandler<StakeholderKycRejected>(customTelemetryContext, currentActorAccessor, messageContext, messageInboxRepository, unitOfWork, timeProvider, logger)
{
    protected override async Task HandleAsyncInternal(StakeholderKycRejected message, CancellationToken cancellationToken)
    {
        if (!message.StakeholderId.HasValue || message.KycVerificationId == Guid.Empty)
        {
            throw new CannotProcessMessageNonTransientException("StakeholderKycRejected must contain a stakeholder id and verification id.");
        }

        var stakeholder = await stakeholderReadModelRepository.GetByStakeholderIdAsync(message.StakeholderId.Value, cancellationToken);
        if (stakeholder is null || stakeholder.TenantId != message.TenantId)
        {
            logger.LogWarning(
                "Skipping KYC rejected email for verification {KycVerificationId} because the stakeholder does not match the event tenant.",
                message.KycVerificationId);
            return;
        }

        await commandSender.SendAsync(
            NotificationCommandFactory.CreateEmail(
                stakeholder,
                NotificationType.KycRejected,
                new KycRejectedPayload(stakeholder.FirstName),
                message.KycVerificationId),
            cancellationToken);
    }
}
