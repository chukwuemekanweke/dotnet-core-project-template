using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Domain.Common.Money;

/// <summary>
/// The number of decimal places each supported currency allows (its ISO 4217 exponent). Every first-party amount is
/// an actual currency value such as <c>1500.50m</c> for NGN 1,500.50; this table only says how many fractional digits
/// such a value may carry. It never rescales an amount. A currency missing here has no supported precision and its
/// amounts must be rejected rather than guessed.
/// </summary>
public static class CurrencyPrecision
{
    /// <summary>ISO 4217 defines no currency with more than four decimal places.</summary>
    public const int MaximumDecimalPlaces = 4;

    private static readonly IReadOnlyDictionary<string, int> DecimalPlacesByCurrency =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["EUR"] = 2,
            ["GBP"] = 2,
            ["GHS"] = 2,
            ["KES"] = 2,
            ["NGN"] = 2,
            ["USD"] = 2,
            ["XAF"] = 0,
            ["XOF"] = 0,
            ["ZAR"] = 2
        };

    public static bool TryGetDecimalPlaces(string? currencyCode, out int decimalPlaces)
    {
        decimalPlaces = 0;
        return !string.IsNullOrWhiteSpace(currencyCode) &&
               DecimalPlacesByCurrency.TryGetValue(currencyCode.Trim(), out decimalPlaces);
    }

    /// <summary>True when <paramref name="amount"/> has no more fractional digits than <paramref name="decimalPlaces"/>.</summary>
    public static bool HasSupportedPrecision(decimal amount, int decimalPlaces)
    {
        if (decimalPlaces is < 0 or > MaximumDecimalPlaces)
        {
            throw new ArgumentOutOfRangeException(
                nameof(decimalPlaces),
                decimalPlaces,
                $"Currency precision must be between 0 and {MaximumDecimalPlaces} decimal places.");
        }

        return decimal.Round(amount, decimalPlaces, MidpointRounding.ToEven) == amount;
    }

    /// <summary>
    /// True when the currency is supported, the amount is within the persisted monetary range and it carries no
    /// more fractional digits than the currency allows. Zero is accepted; callers that require a positive amount
    /// check that separately.
    /// </summary>
    public static bool IsSupportedAmount(decimal amount, string? currencyCode) =>
        TryGetDecimalPlaces(currencyCode, out var decimalPlaces) &&
        MonetaryAmount.IsWithinRange(amount) &&
        HasSupportedPrecision(amount, decimalPlaces);

    /// <summary>
    /// Throws <see cref="UnsupportedMonetaryAmountException"/> unless <paramref name="amount"/> is a supported amount
    /// of <paramref name="currencyCode"/>. Amounts are never rounded to fit.
    /// </summary>
    public static void EnsureSupportedAmount(decimal amount, string? currencyCode, string fieldName)
    {
        if (!TryGetDecimalPlaces(currencyCode, out var decimalPlaces))
        {
            throw new UnsupportedMonetaryAmountException(
                fieldName,
                $"Currency '{currencyCode}' has no supported decimal precision.");
        }

        if (!MonetaryAmount.IsWithinRange(amount))
        {
            throw new UnsupportedMonetaryAmountException(
                fieldName,
                $"{fieldName} must be between 0 and {MonetaryAmount.MaximumValue}.");
        }

        if (!HasSupportedPrecision(amount, decimalPlaces))
        {
            throw new UnsupportedMonetaryAmountException(
                fieldName,
                $"{fieldName} cannot have more than {decimalPlaces} decimal places for {currencyCode!.Trim().ToUpperInvariant()}.");
        }
    }

    /// <summary>
    /// Formats an actual currency amount for display, e.g. 1500.50 NGN as "NGN 1,500.50". Returns false for a
    /// negative amount, an unsupported currency or an amount with more fractional digits than the currency allows.
    /// </summary>
    public static bool TryFormat(decimal amount, string? currencyCode, string language, out string formatted)
    {
        formatted = string.Empty;
        if (amount < 0 ||
            !TryGetDecimalPlaces(currencyCode, out var decimalPlaces) ||
            !HasSupportedPrecision(amount, decimalPlaces))
        {
            return false;
        }

        formatted = EmailValueFormatter.FormatMoney(amount, currencyCode!, language, decimalPlaces);
        return true;
    }
}
