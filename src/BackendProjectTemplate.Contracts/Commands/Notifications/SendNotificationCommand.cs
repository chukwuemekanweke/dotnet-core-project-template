namespace BackendProjectTemplate.Contracts.Commands.Notifications;

public sealed record SendNotificationCommand : BaseCommand
{
    public SendNotificationCommand(
        Guid tenantId,
        Guid countryId,
        NotificationType notificationType,
        NotificationMedium notificationMedium,
        NotificationContent notificationContent)
    {
        TenantId = tenantId;
        CountryId = countryId;
        NotificationType = notificationType;
        NotificationMedium = notificationMedium;
        NotificationContent = notificationContent;
    }

    public Guid CountryId { get; }
    public NotificationType NotificationType { get; }
    public NotificationMedium NotificationMedium { get; }
    public NotificationContent NotificationContent { get; }
    public string Language { get; init; } = "en";

    /// <summary>
    /// Optional instant after which the notification must not be delivered, for example an OTP expiry.
    /// Absent on older messages, which are delivered as before.
    /// </summary>
    public DateTimeOffset? DeliverBeforeUtc { get; init; }
}
