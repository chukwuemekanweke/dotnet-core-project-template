using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

/// <param name="AccessEndsAtUtc">Set for a cancellation at period end; null when access ended immediately.</param>
internal sealed record SubscriptionCancelledPayload(
    string? FirstName,
    string PlanName,
    DateTimeOffset? AccessEndsAtUtc) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["PlanName"] = PlanName.Trim(),
            ["AccessEndsAt"] = AccessEndsAtUtc is { } endsAt ? EmailValueFormatter.FormatDate(endsAt, language) : string.Empty
        };
}
