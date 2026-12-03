namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal sealed record SignInSuccessfulPayload(string IpAddress, string UserAgent) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["IpAddress"] = IpAddress,
            ["UserAgent"] = UserAgent
        };
}
