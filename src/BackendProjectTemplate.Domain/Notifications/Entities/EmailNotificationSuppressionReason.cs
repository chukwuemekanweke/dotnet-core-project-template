namespace BackendProjectTemplate.Domain.Notifications.Entities;

public enum EmailNotificationSuppressionReason
{
    Expired = 1,
    OptedOut = 2,
    AuthorizationRevoked = 3,
    RecipientChanged = 4,
    ExportUnavailable = 5
}
