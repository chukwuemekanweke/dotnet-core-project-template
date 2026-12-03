using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal sealed record PasswordResetSuccessfulPayload(
    string? FirstName,
    DateTimeOffset ChangedAtUtc,
    string? DeviceDescription) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["ChangedAtUtc"] = EmailValueFormatter.FormatDateTime(ChangedAtUtc, language),
            ["DeviceDescription"] = DeviceDescription ?? string.Empty
        };
}
