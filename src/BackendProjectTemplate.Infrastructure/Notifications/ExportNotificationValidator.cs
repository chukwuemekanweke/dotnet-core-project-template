using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Notifications.Entities;

namespace BackendProjectTemplate.Infrastructure.Notifications;

public sealed class ExportNotificationValidator(
    IRepository<ExportRequest> exportRepository,
    ExportRequesterValidator requesterValidator,
    TimeProvider timeProvider) : IExportNotificationValidator
{
    public async Task<EmailNotificationSuppressionReason?> GetSuppressionReasonAsync(
        SendNotificationCommand command,
        EmailNotificationContent content,
        CancellationToken cancellationToken)
    {
        if (command.NotificationType != NotificationType.ExportReady)
        {
            return null;
        }

        if (!content.Content.TryGetValue("ExportId", out var value) || !Guid.TryParse(value, out var exportId))
        {
            throw new NotificationConfigurationException("The export notification payload does not contain a valid export identifier.");
        }

        var export = await exportRepository.GetByIdAsync(exportId, cancellationToken);
        if (export is null || export.Status != ExportStatus.Completed || export.IsExpired(timeProvider.GetUtcNow()))
        {
            return EmailNotificationSuppressionReason.ExportUnavailable;
        }

        var validation = await requesterValidator.ValidateAsync(export, command.StakeholderId, cancellationToken);
        if (validation.Status == ExportRequesterValidationStatus.AuthorizationRevoked)
        {
            return EmailNotificationSuppressionReason.AuthorizationRevoked;
        }

        return !validation.IsValid ||
            !string.Equals(content.To, export.RecipientEmail, StringComparison.OrdinalIgnoreCase)
                ? EmailNotificationSuppressionReason.RecipientChanged
                : null;
    }
}
