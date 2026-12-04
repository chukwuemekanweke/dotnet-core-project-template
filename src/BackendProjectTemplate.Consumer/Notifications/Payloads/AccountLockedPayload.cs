using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal sealed record AccountLockedPayload(DateTimeOffset LockedUntilUtc) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["LockedUntilUtc"] = EmailValueFormatter.FormatDateTime(LockedUntilUtc, language)
        };
}
