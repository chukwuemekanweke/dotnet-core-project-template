using BackendProjectTemplate.Domain.Common.Money;

namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// Monetary representation version 1: actual currency amounts persisted as <c>numeric(28,9)</c>, rounded to the
/// snapshotted currency decimal places with midpoint-to-even. Quantities are <c>numeric(18,6)</c>.
/// Every amount and every calculated total is validated against these bounds before persistence.
/// </summary>
public static class FinancialDocumentMoney
{
    public const int AmountPrecision = MonetaryAmount.Precision;
    public const int AmountScale = MonetaryAmount.Scale;
    public const int QuantityPrecision = 18;
    public const int QuantityScale = 6;

    /// <summary>ISO 4217 defines no currency with more than four decimal places; larger values are unsupported.</summary>
    public const byte MaximumCurrencyDecimalPlaces = CurrencyPrecision.MaximumDecimalPlaces;

    /// <summary>The largest value representable by <c>numeric(28,9)</c>: 19 integer and 9 fractional digits.</summary>
    public const decimal MaximumAmount = MonetaryAmount.MaximumValue;

    /// <summary>The largest value representable by <c>numeric(18,6)</c>: 12 integer and 6 fractional digits.</summary>
    public const decimal MaximumQuantity = 999_999_999_999.999999m;

    /// <summary>
    /// Validates a positive amount taken from a payment or subscription snapshot. Amounts are already actual currency
    /// values, so nothing is rescaled; an amount the currency cannot represent is rejected, never rounded.
    /// </summary>
    public static decimal FromSourceAmount(decimal amount, byte currencyDecimalPlaces, string parameterName)
    {
        ValidateCurrencyDecimalPlaces(currencyDecimalPlaces);
        if (amount <= 0 || !HasSupportedScale(EnsureWithinRange(amount, parameterName), currencyDecimalPlaces))
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                $"Source amounts must be positive with at most {currencyDecimalPlaces} decimal places.");
        }

        return amount;
    }

    public static decimal Round(decimal amount, byte currencyDecimalPlaces)
    {
        ValidateCurrencyDecimalPlaces(currencyDecimalPlaces);
        return decimal.Round(amount, currencyDecimalPlaces, MidpointRounding.ToEven);
    }

    public static bool HasSupportedScale(decimal amount, byte currencyDecimalPlaces)
    {
        ValidateCurrencyDecimalPlaces(currencyDecimalPlaces);
        return Round(amount, currencyDecimalPlaces) == amount;
    }

    public static decimal EnsureWithinRange(decimal amount, string parameterName) =>
        MonetaryAmount.IsWithinRange(amount)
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

    public static void ValidateCurrencyDecimalPlaces(byte currencyDecimalPlaces)
    {
        if (currencyDecimalPlaces > MaximumCurrencyDecimalPlaces)
        {
            throw new ArgumentOutOfRangeException(
                nameof(currencyDecimalPlaces),
                $"Currency precision cannot exceed {MaximumCurrencyDecimalPlaces} decimal places.");
        }
    }
}
