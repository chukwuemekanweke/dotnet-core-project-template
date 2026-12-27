using BackendProjectTemplate.Contracts.Commands.Notifications;

namespace BackendProjectTemplate.Infrastructure.Notifications;

public interface IExportNotificationValidator
{
    Task<ExportNotificationValidationResult?> ValidateAsync(
        SendNotificationCommand command,
        EmailNotificationContent content,
        CancellationToken cancellationToken);
}
