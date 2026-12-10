namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// Monetary representation version 1: decimal major units persisted as <c>numeric(28,9)</c>, rounded to the
/// snapshotted ISO 4217 minor-unit exponent with midpoint-to-even. Quantities are <c>numeric(18,6)</c>.
/// Every amount and every calculated total is validated against these bounds before persistence.
/// </summary>
public static class FinancialDocumentMoney
{
    public const int AmountPrecision = 28;
    public const int AmountScale = 9;
    public const int QuantityPrecision = 18;
    public const int QuantityScale = 6;

    /// <summary>ISO 4217 defines no exponent above four; larger exponents are unsupported.</summary>
    public const byte MaximumCurrencyExponent = 4;

    /// <summary>The largest value representable by <c>numeric(28,9)</c>: 19 integer and 9 fractional digits.</summary>
    public const decimal MaximumAmount = 9_999_999_999_999_999_999.999999999m;

    /// <summary>The largest value representable by <c>numeric(18,6)</c>: 12 integer and 6 fractional digits.</summary>
    public const decimal MaximumQuantity = 999_999_999_999.999999m;

    public static decimal FromWholeMinorUnits(decimal amount, byte currencyMinorUnitExponent)
    {
        ValidateCurrencyExponent(currencyMinorUnitExponent);
        if (amount <= 0 || decimal.Truncate(amount) != amount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amounts must be positive whole minor units.");
        }

        return EnsureWithinRange(amount / PowerOfTen(currencyMinorUnitExponent), nameof(amount));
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

    public static decimal EnsureWithinRange(decimal amount, string parameterName) =>
        amount is >= 0 and <= MaximumAmount
            ? amount
            : throw new ArgumentOutOfRangeException(
                parameterName,
                $"Monetary amounts must be between 0 and {MaximumAmount} (numeric({AmountPrecision},{AmountScale})).");

    /// <summary>Checked addition that also rejects totals the persisted precision cannot represent.</summary>
    public static decimal Add(decimal left, decimal right, string parameterName)
    {
        try
        {
            return EnsureWithinRange(checked(left + right), parameterName);
        }
        catch (OverflowException exception)
        {
            throw new ArgumentOutOfRangeException(parameterName, exception.Message);
        }
    }

    public static decimal Multiply(decimal left, decimal right, string parameterName)
    {
        try
        {
            return checked(left * right);
        }
        catch (OverflowException exception)
        {
            throw new ArgumentOutOfRangeException(parameterName, exception.Message);
        }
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
