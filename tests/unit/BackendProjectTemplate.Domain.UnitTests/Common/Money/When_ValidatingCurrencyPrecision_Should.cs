using BackendProjectTemplate.Domain.Common.Money;

namespace BackendProjectTemplate.Domain.UnitTests.Common.Money;

public sealed class When_ValidatingCurrencyPrecision_Should
{
    [Theory]
    [InlineData("NGN", 2)]
    [InlineData("usd", 2)]
    [InlineData("XAF", 0)]
    [InlineData("XOF", 0)]
    public void ResolveTheSupportedDecimalPlaces(string currencyCode, int expected)
    {
        CurrencyPrecision.TryGetDecimalPlaces(currencyCode, out var decimalPlaces).ShouldBeTrue();
        decimalPlaces.ShouldBe(expected);
    }

    [Theory]
    [InlineData("KWD")]
    [InlineData("JPY")]
    [InlineData("XYZ")]
    [InlineData(" ")]
    [InlineData(null)]
    public void NotInventAPrecisionForAnUnsupportedCurrency(string? currencyCode)
    {
        CurrencyPrecision.TryGetDecimalPlaces(currencyCode, out _).ShouldBeFalse();
        CurrencyPrecision.IsSupportedAmount(1500m, currencyCode).ShouldBeFalse();
    }

    [Theory]
    [InlineData(1500.50, "NGN")]
    [InlineData(1500.5, "NGN")]
    [InlineData(25.99, "USD")]
    [InlineData(0, "NGN")]
    [InlineData(1500, "XOF")]
    [InlineData(1500.000, "XAF")]
    public void AcceptActualAmountsTheCurrencyCanRepresent(decimal amount, string currencyCode) =>
        CurrencyPrecision.IsSupportedAmount(amount, currencyCode).ShouldBeTrue();

    [Theory]
    [InlineData(1500.505, "NGN")]
    [InlineData(25.001, "USD")]
    [InlineData(1500.5, "XOF")]
    [InlineData(-1, "NGN")]
    public void RejectAmountsTheCurrencyCannotRepresentWithoutRounding(decimal amount, string currencyCode)
    {
        CurrencyPrecision.IsSupportedAmount(amount, currencyCode).ShouldBeFalse();
        Should.Throw<UnsupportedMonetaryAmountException>(
            () => CurrencyPrecision.EnsureSupportedAmount(amount, currencyCode, "Amount"))
            .FieldName.ShouldBe("Amount");
    }

    [Fact]
    public void RejectAmountsBeyondThePersistedMonetaryRange()
    {
        CurrencyPrecision.IsSupportedAmount(9_999_999_999_999_999_999m, "XOF").ShouldBeTrue();
        CurrencyPrecision.IsSupportedAmount(9_999_999_999_999_999_999.99m, "NGN").ShouldBeTrue();
        CurrencyPrecision.IsSupportedAmount(10_000_000_000_000_000_000m, "XOF").ShouldBeFalse();
        CurrencyPrecision.IsSupportedAmount(decimal.MaxValue, "XOF").ShouldBeFalse();
    }

    [Fact]
    public void RejectAPrecisionBeyondTheIsoMaximum() =>
        Should.Throw<ArgumentOutOfRangeException>(() => CurrencyPrecision.HasSupportedPrecision(1m, 5));
}
