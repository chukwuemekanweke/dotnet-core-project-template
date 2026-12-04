namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

/// <summary>
/// Only sent for <c>Failed</c> payments. The provider's failure text is not customer-safe, so the template shows
/// generic, server-owned wording instead of a reason, and makes no claim about whether the customer was charged.
/// </summary>
/// <param name="Amount">Already formatted from the payment's minor-unit amount.</param>
/// <param name="PaymentProvider">The provider's display name; null or blank omits the row.</param>
internal sealed record PaymentFailedPayload(
    string? FirstName,
    bool IsWalletTopUp,
    string Amount,
    string MerchantReference,
    string? PaymentProvider) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["IsWalletTopUp"] = IsWalletTopUp ? "true" : string.Empty,
            ["Amount"] = Amount,
            ["MerchantReference"] = MerchantReference.Trim(),
            ["PaymentProvider"] = PaymentProvider?.Trim() ?? string.Empty
        };
}
