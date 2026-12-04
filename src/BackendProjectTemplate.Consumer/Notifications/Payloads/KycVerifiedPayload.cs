namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal sealed record KycVerifiedPayload(string? FirstName) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty
        };
}
