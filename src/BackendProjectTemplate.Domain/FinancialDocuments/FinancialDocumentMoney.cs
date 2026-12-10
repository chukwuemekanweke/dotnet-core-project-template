namespace BackendProjectTemplate.Domain.FinancialDocuments;

public static class FinancialDocumentMoney
{
    public const int AmountPrecision = 28;
    public const int AmountScale = 9;
    public const byte MaximumCurrencyExponent = AmountScale;

    public static decimal FromWholeMinorUnits(decimal amount, byte currencyMinorUnitExponent)
    {
        ValidateCurrencyExponent(currencyMinorUnitExponent);
        if (amount <= 0 || decimal.Truncate(amount) != amount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amounts must be positive whole minor units.");
        }

        return amount / PowerOfTen(currencyMinorUnitExponent);
    }

    public static decimal Round(decimal amount, byte currencyMinorUnitExponent)
    {
        ValidateCurrencyExponent(currencyMinorUnitExponent);
        return decimal.Round(amount, currencyMinorUnitExponent, MidpointRounding.ToEven);
    }

    public static bool HasSupportedScale(decimal amount, byte currencyMinorUnitExponent)
    {
        ValidateCurrencyExponent(currencyMinorUnitExponent);
        return Round(amount, currencyMinorUnitExponent) == amount;
    }

    public static void ValidateCurrencyExponent(byte currencyMinorUnitExponent)
    {
        if (currencyMinorUnitExponent > MaximumCurrencyExponent)
        {
            throw new ArgumentOutOfRangeException(
                nameof(currencyMinorUnitExponent),
                $"Currency precision cannot exceed {MaximumCurrencyExponent} decimal places.");
        }
    }

    private static decimal PowerOfTen(byte exponent)
    {
        var result = 1m;
        for (var index = 0; index < exponent; index++)
        {
            result *= 10m;
        }

        return result;
    }
}
