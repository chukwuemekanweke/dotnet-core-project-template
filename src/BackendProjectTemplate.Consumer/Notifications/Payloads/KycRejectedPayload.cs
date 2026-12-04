namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

/// <summary>
/// No rejection reason is sent: the provider returns no customer-safe reason, and raw provider output must
/// never reach the email. A rejected attempt is not active, so a new attempt can always be started.
/// </summary>
internal sealed record KycRejectedPayload(string? FirstName) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty
        };
}
