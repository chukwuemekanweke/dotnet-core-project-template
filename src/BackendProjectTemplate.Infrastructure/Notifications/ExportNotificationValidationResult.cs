using BackendProjectTemplate.Domain.Notifications.Entities;

namespace BackendProjectTemplate.Infrastructure.Notifications;

public sealed record ExportNotificationValidationResult(
    EmailNotificationSuppressionReason? SuppressionReason,
    bool UseUserPortal);
