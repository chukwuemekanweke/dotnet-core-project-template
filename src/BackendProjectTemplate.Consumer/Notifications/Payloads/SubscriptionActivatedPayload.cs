using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Subscriptions;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal sealed record SubscriptionActivatedPayload(
    string? FirstName,
    string PlanName,
    BillingInterval BillingInterval,
    DateTimeOffset PeriodStartUtc,
    DateTimeOffset PeriodEndUtc,
    bool AutoRenew) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["PlanName"] = PlanName.Trim(),
            ["PlanSummary"] = SubscriptionPlanLabel.WithInterval(PlanName, BillingInterval, language),
            ["PeriodStart"] = EmailValueFormatter.FormatDate(PeriodStartUtc, language),
            ["PeriodEnd"] = EmailValueFormatter.FormatDate(PeriodEndUtc, language),
            ["AutoRenew"] = SubscriptionPlanLabel.OnOff(AutoRenew, language)
        };
}
