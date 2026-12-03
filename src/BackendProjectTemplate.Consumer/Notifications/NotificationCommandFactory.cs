using BackendProjectTemplate.Consumer.Notifications.Payloads;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;

namespace BackendProjectTemplate.Consumer.Notifications;

internal static class NotificationCommandFactory
{
    /// <summary>
    /// Builds an email command for a stakeholder resolved from committed state, never from request input.
    /// When <paramref name="sourceId"/> is supplied the message ID is derived from it, so the same business
    /// event always produces the same notification message.
    /// </summary>
    public static SendNotificationCommand CreateEmail(
        StakeholderReadModel recipient,
        NotificationType notificationType,
        IEmailNotificationPayload payload,
        Guid? sourceId = null,
        string? discriminator = null,
        DateTimeOffset? deliverBeforeUtc = null)
    {
        var command = new SendNotificationCommand(
            recipient.TenantId,
            recipient.CountryId,
            notificationType,
            NotificationMedium.Email,
            new EmailNotificationContent(recipient.EmailAddress, payload.ToDictionary(recipient.Language)))
        {
            StakeholderId = recipient.StakeholderId,
            TenantId = recipient.TenantId,
            Language = recipient.Language,
            DeliverBeforeUtc = deliverBeforeUtc
        };

        if (sourceId is { } source)
        {
            command.MessageId = NotificationMessageId.Derive(source, notificationType, discriminator);
        }

        return command;
    }
}
