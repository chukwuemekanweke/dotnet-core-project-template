namespace BackendProjectTemplate.Domain.Common.Money;

/// <summary>
/// The persisted representation shared by every first-party monetary column: an actual currency amount (never minor
/// units) stored as <c>numeric(28,9)</c>. Currency-specific precision is a separate concern, see
/// <see cref="CurrencyPrecision"/>.
/// </summary>
public static class MonetaryAmount
{
    public const int Precision = 28;
    public const int Scale = 9;

    /// <summary>The largest value representable by <c>numeric(28,9)</c>: 19 integer and 9 fractional digits.</summary>
    public const decimal MaximumValue = 9_999_999_999_999_999_999.999999999m;

    public static bool IsWithinRange(decimal amount) => amount is >= 0 and <= MaximumValue;
}
