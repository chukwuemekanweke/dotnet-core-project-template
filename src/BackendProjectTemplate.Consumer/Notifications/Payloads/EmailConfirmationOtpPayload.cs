using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal sealed record EmailConfirmationOtpPayload(
    string? FirstName,
    string OtpCode,
    DateTimeOffset ExpiresAtUtc) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            [SensitiveNotificationContentKeys.OtpCode] = OtpCode,
            ["OtpExpiresAtUtc"] = EmailValueFormatter.FormatDateTime(ExpiresAtUtc, language)
        };
}
