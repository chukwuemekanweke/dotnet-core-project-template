namespace BackendProjectTemplate.Domain.Common.Formatting;

/// <summary>
/// ISO 4217 minor-unit exponents for currencies the platform can display. Stored amounts are whole minor units;
/// an amount in a currency missing here must not be shown rather than guessed.
/// </summary>
public static class CurrencyMinorUnits
{
    private static readonly IReadOnlyDictionary<string, int> Exponents =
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

    public static bool TryGetExponent(string? currencyCode, out int exponent)
    {
        exponent = 0;
        return !string.IsNullOrWhiteSpace(currencyCode) && Exponents.TryGetValue(currencyCode.Trim(), out exponent);
    }

    /// <summary>Formats a whole minor-unit amount for display, e.g. 1500000 NGN as "NGN 15,000.00".</summary>
    public static bool TryFormat(decimal minorUnitAmount, string? currencyCode, string language, out string formatted)
    {
        formatted = string.Empty;
        if (!TryGetExponent(currencyCode, out var exponent) ||
            minorUnitAmount < 0 ||
            decimal.Truncate(minorUnitAmount) != minorUnitAmount)
        {
            return false;
        }

        var divisor = exponent == 0 ? 1m : (decimal)Math.Pow(10, exponent);
        formatted = EmailValueFormatter.FormatMoney(minorUnitAmount / divisor, currencyCode!, language, exponent);
        return true;
    }
}
