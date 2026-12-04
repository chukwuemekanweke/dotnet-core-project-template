using BackendProjectTemplate.Domain.Common.Localization;
using System.Globalization;

namespace BackendProjectTemplate.Domain.Common.Formatting;

public static class EmailValueFormatter
{
    public static string FormatDateTime(DateTimeOffset value, string language)
    {
        var culture = ResolveCulture(language);
        return value.UtcDateTime.ToString("d MMM yyyy · HH:mm 'UTC'", culture);
    }

    public static string FormatDate(DateTimeOffset value, string language)
    {
        var culture = ResolveCulture(language);
        return value.UtcDateTime.ToString("d MMM yyyy", culture);
    }

    public static string FormatMoney(decimal amount, string currencyCode, string language, int decimalDigits = 2)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(decimalDigits);
        if (decimalDigits > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(decimalDigits), "Currency precision must not exceed four decimal places.");
        }

        var normalizedCurrency = currencyCode?.Trim().ToUpperInvariant();
        if (normalizedCurrency is null || normalizedCurrency.Length != 3 || !normalizedCurrency.All(char.IsAsciiLetterUpper))
        {
            throw new ArgumentException("Currency code must be a three-letter ISO code.", nameof(currencyCode));
        }

        return $"{normalizedCurrency} {amount.ToString($"N{decimalDigits}", ResolveCulture(language))}";
    }

    private static CultureInfo ResolveCulture(string? language) =>
        language?.Trim().StartsWith(SupportedLanguages.French, StringComparison.OrdinalIgnoreCase) == true
            ? CultureInfo.GetCultureInfo("fr-FR")
            : CultureInfo.GetCultureInfo("en-GB");
}
