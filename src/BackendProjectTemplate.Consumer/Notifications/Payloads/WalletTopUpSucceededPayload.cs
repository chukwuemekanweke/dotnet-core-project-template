using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

/// <summary>
/// The wallet balance and a receipt are deliberately absent: the email confirms the funded amount and links to the
/// wallet for the authoritative balance; receipts belong to the financial-document notifications.
/// </summary>
/// <param name="AmountCredited">Already formatted from the credited minor-unit amount.</param>
/// <param name="PaymentProvider">The provider's display name; null or blank omits the row.</param>
internal sealed record WalletTopUpSucceededPayload(
    string? FirstName,
    string AmountCredited,
    string MerchantReference,
    DateTimeOffset CreditedAtUtc,
    string? PaymentProvider) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["AmountCredited"] = AmountCredited,
            ["MerchantReference"] = MerchantReference.Trim(),
            ["CreditedAt"] = EmailValueFormatter.FormatDateTime(CreditedAtUtc, language),
            ["PaymentProvider"] = PaymentProvider?.Trim() ?? string.Empty
        };
}
