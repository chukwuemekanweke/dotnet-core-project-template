using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Notifications.Entities;

namespace BackendProjectTemplate.Infrastructure.Notifications;

public interface IExportNotificationValidator
{
    Task<EmailNotificationSuppressionReason?> GetSuppressionReasonAsync(
        SendNotificationCommand command,
        EmailNotificationContent content,
        CancellationToken cancellationToken);
}
