using BackendProjectTemplate.Domain.Common.Money;

namespace BackendProjectTemplate.Infrastructure.Payments;

/// <summary>
/// Outbound conversion for provider contracts that take whole lowest currency units (kobo for NGN). The platform's
/// amounts are actual currency values, so this is used only inside the adapters whose external contract requires it:
/// NGN 1,500.50 becomes 150050 and XOF 1500 stays 1500. Unsupported precision and values that do not fit a 64-bit
/// integer are rejected; nothing is truncated or rounded.
/// </summary>
internal static class ProviderMinorUnits
{
    public static long FromAmount(decimal amount, string currencyCode, string providerName)
    {
        if (amount <= 0)
        {
            throw new InvalidOperationException($"{providerName} amount must be greater than zero.");
        }

        if (!CurrencyPrecision.TryGetDecimalPlaces(currencyCode, out var decimalPlaces))
        {
            throw new InvalidOperationException($"Currency '{currencyCode}' has no supported precision for {providerName}.");
        }

        if (!CurrencyPrecision.HasSupportedPrecision(amount, decimalPlaces))
        {
            throw new InvalidOperationException(
                $"{providerName} amount cannot have more than {decimalPlaces} decimal places for {currencyCode.Trim().ToUpperInvariant()}.");
        }

        decimal lowestUnits = amount;
        try
        {
            for (var place = 0; place < decimalPlaces; place++)
            {
                lowestUnits = checked(lowestUnits * 10m);
            }
        }
        catch (OverflowException exception)
        {
            throw new InvalidOperationException($"{providerName} amount is too large.", exception);
        }

        if (lowestUnits > long.MaxValue)
        {
            throw new InvalidOperationException($"{providerName} amount is too large.");
        }

        return decimal.ToInt64(lowestUnits);
    }
}
