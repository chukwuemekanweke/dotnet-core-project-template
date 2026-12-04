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
/// Sends the identity-verified email. The notification ID is derived from the verification attempt, so one
/// attempt produces at most one email even if the event were delivered or published again.
/// </summary>
public sealed class StakeholderKycVerifiedHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IStakeholderReadModelRepository stakeholderReadModelRepository,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<StakeholderKycVerifiedHandler> logger,
    IRepository<MessageInbox> messageInboxRepository) : BaseMessageHandler<StakeholderKycVerified>(customTelemetryContext, currentActorAccessor, messageContext, messageInboxRepository, unitOfWork, timeProvider, logger)
{
    protected override async Task HandleAsyncInternal(StakeholderKycVerified message, CancellationToken cancellationToken)
    {
        if (!message.StakeholderId.HasValue || message.KycVerificationId == Guid.Empty)
        {
            throw new CannotProcessMessageNonTransientException("StakeholderKycVerified must contain a stakeholder id and verification id.");
        }

        var stakeholder = await stakeholderReadModelRepository.GetByStakeholderIdAsync(message.StakeholderId.Value, cancellationToken);
        if (stakeholder is null || stakeholder.TenantId != message.TenantId)
        {
            logger.LogWarning(
                "Skipping KYC verified email for verification {KycVerificationId} because the stakeholder does not match the event tenant.",
                message.KycVerificationId);
            return;
        }

        await commandSender.SendAsync(
            NotificationCommandFactory.CreateEmail(
                stakeholder,
                NotificationType.KycVerified,
                new KycVerifiedPayload(stakeholder.FirstName),
                message.KycVerificationId),
            cancellationToken);
    }
}
