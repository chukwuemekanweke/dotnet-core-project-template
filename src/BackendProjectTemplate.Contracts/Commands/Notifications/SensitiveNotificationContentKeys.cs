namespace BackendProjectTemplate.Contracts.Commands.Notifications;

/// <summary>
/// Notification content keys whose values are one-time secrets. They are rendered into the email body only,
/// never into subjects, URLs, logs or telemetry, and are redacted from the outbox after dispatch.
/// </summary>
public static class SensitiveNotificationContentKeys
{
    public const string OtpCode = "OtpCode";

    public static readonly IReadOnlyCollection<string> All = [OtpCode];
}
