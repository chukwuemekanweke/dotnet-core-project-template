using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Subscriptions;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

/// <param name="RenewalAmount">Already formatted from the minor-unit amount the renewal will charge.</param>
internal sealed record UpcomingRenewalPayload(
    string? FirstName,
    string PlanName,
    BillingInterval BillingInterval,
    DateTimeOffset RenewsAtUtc,
    string RenewalAmount) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["PlanSummary"] = SubscriptionPlanLabel.WithInterval(PlanName, BillingInterval, language),
            ["RenewsAt"] = EmailValueFormatter.FormatDate(RenewsAtUtc, language),
            ["RenewalAmount"] = RenewalAmount
        };
}
