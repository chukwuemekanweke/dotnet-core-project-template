using System.Globalization;

namespace BackendProjectTemplate.Infrastructure.Payments.Bachs;

/// <summary>
/// Bachs exchanges amounts as decimal strings in the currency's actual value (NGN 1,500.50 is <c>"1500.50"</c>), which
/// is the platform's own representation, so amounts are formatted and parsed but never rescaled. Only NGN and USD are
/// supported by this integration.
/// </summary>
internal static class BachsAmountConverter
{
    private static readonly IReadOnlyDictionary<string, int> SupportedCurrencyPrecision =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["NGN"] = 2,
            ["USD"] = 2
        };

    /// <summary>Formats a positive amount with exactly the currency's decimal places, e.g. 1500.5 NGN as "1500.50".</summary>
    public static string FormatAmount(decimal amount, string currencyCode)
    {
        var precision = GetPrecision(currencyCode);
        if (amount <= 0)
        {
            throw new InvalidOperationException("Bachs amount must be greater than zero.");
        }

        if (decimal.Round(amount, precision, MidpointRounding.ToEven) != amount)
        {
            throw new InvalidOperationException(
                $"Bachs amount cannot have more than {precision} decimal places for {currencyCode.Trim().ToUpperInvariant()}.");
        }

        return amount.ToString($"F{precision}", CultureInfo.InvariantCulture);
    }

    /// <summary>Parses a positive Bachs decimal amount string into the actual currency amount it states.</summary>
    public static decimal ParseAmount(string amount, string currencyCode)
    {
        var precision = GetPrecision(currencyCode);
        if (!decimal.TryParse(amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
        {
            throw new InvalidOperationException("Bachs returned an invalid amount.");
        }

        if (decimal.Round(parsed, precision, MidpointRounding.ToEven) != parsed)
        {
            throw new InvalidOperationException("Bachs returned an amount with unsupported currency precision.");
        }

        return parsed;
    }

    private static int GetPrecision(string currencyCode) =>
        SupportedCurrencyPrecision.TryGetValue(currencyCode.Trim(), out var precision)
            ? precision
            : throw new InvalidOperationException($"Currency '{currencyCode}' is not supported by the Bachs integration.");
}
