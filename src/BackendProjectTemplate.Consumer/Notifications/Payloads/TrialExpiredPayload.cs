namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

/// <summary>No data-retention period is stated: the backend has no retention policy for expired trials.</summary>
internal sealed record TrialExpiredPayload(string? FirstName) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty
        };
}
