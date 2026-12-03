using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal sealed record SubscriptionRenewalReminderPayload(DateTimeOffset PeriodEndUtc) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["PeriodEnd"] = EmailValueFormatter.FormatDate(PeriodEndUtc, language)
        };
}
