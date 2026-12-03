using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

/// <summary>The administrator who made the allocation is deliberately not named.</summary>
internal sealed record SubscriptionAllocatedPayload(
    string? FirstName,
    string PlanName,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset? EndsAtUtc,
    bool IsTrial) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["PlanName"] = PlanName.Trim(),
            ["StartsAt"] = EmailValueFormatter.FormatDate(StartsAtUtc, language),
            ["EndsAt"] = EndsAtUtc is { } endsAt ? EmailValueFormatter.FormatDate(endsAt, language) : string.Empty,
            ["IsTrial"] = IsTrial ? "true" : string.Empty
        };
}
