using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

/// <summary>
/// The new balance and a receipt are deliberately absent: there is no balance snapshot or receipt record
/// to quote from (BE-DS-005, BE-DOC).
/// </summary>
/// <param name="AmountCredited">Already formatted from the credited minor-unit amount.</param>
internal sealed record WalletTopUpSucceededPayload(
    string? FirstName,
    string AmountCredited,
    string MerchantReference,
    DateTimeOffset CreditedAtUtc) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["AmountCredited"] = AmountCredited,
            ["MerchantReference"] = MerchantReference.Trim(),
            ["CreditedAt"] = EmailValueFormatter.FormatDateTime(CreditedAtUtc, language)
        };
}
