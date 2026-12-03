namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

/// <summary>
/// Only sent for <c>Failed</c> payments, where "you have not been charged" is true. The provider's failure text
/// is not customer-safe, so no reason is shown.
/// </summary>
/// <param name="Amount">Already formatted from the payment's minor-unit amount.</param>
internal sealed record PaymentFailedPayload(
    string? FirstName,
    bool IsWalletTopUp,
    string Amount,
    string MerchantReference) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["IsWalletTopUp"] = IsWalletTopUp ? "true" : string.Empty,
            ["Amount"] = Amount,
            ["MerchantReference"] = MerchantReference.Trim()
        };
}
