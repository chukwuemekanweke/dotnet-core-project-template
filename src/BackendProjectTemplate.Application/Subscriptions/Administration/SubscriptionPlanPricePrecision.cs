using BackendProjectTemplate.Domain.Common.Money;
using BackendProjectTemplate.Domain.Subscriptions;

namespace BackendProjectTemplate.Application.Subscriptions.Administration;

/// <summary>
/// Checks administrator-supplied plan prices against the plan currency's decimal places. Prices are actual currency
/// amounts (NGN 5,000.50 is <c>5000.50</c>) and are rejected, never rounded, when the currency cannot represent them.
/// </summary>
public static class SubscriptionPlanPricePrecision
{
    /// <summary>Returns a validation message for the first unsupported price, or null when every price is valid.</summary>
    public static string? FindError(IReadOnlyDictionary<BillingInterval, decimal> prices, string currencyCode)
    {
        ArgumentNullException.ThrowIfNull(prices);
        if (!CurrencyPrecision.TryGetDecimalPlaces(currencyCode, out var decimalPlaces))
        {
            return $"Currency '{currencyCode}' has no supported decimal precision for subscription prices.";
        }

        foreach (var (billingInterval, price) in prices.OrderBy(item => item.Key))
        {
            if (!CurrencyPrecision.IsSupportedAmount(price, currencyCode))
            {
                return $"The {billingInterval} price cannot have more than {decimalPlaces} decimal places for {currencyCode.Trim().ToUpperInvariant()}.";
            }
        }

        return null;
    }
}
