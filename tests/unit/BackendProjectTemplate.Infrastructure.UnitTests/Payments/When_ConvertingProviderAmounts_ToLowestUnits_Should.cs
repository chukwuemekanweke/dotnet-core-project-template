using BackendProjectTemplate.Infrastructure.Payments;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Payments;

/// <summary>
/// Credo and SafeHaven take whole lowest currency units, so their adapters scale the platform's actual amount using
/// the currency's own precision and never truncate or round.
/// </summary>
public sealed class When_ConvertingProviderAmounts_ToLowestUnits_Should
{
    [Theory]
    [InlineData(1500.50, "NGN", 150050)]
    [InlineData(1500.5, "NGN", 150050)]
    [InlineData(25.99, "USD", 2599)]
    [InlineData(15000, "NGN", 1500000)]
    [InlineData(1500, "XOF", 1500)]
    [InlineData(1500, "XAF", 1500)]
    public void ScaleUsingTheCurrencyPrecision(decimal amount, string currencyCode, long expected) =>
        ProviderMinorUnits.FromAmount(amount, currencyCode, "Provider").ShouldBe(expected);

    [Theory]
    [InlineData(1500.505, "NGN")]
    [InlineData(1500.5, "XOF")]
    [InlineData(0, "NGN")]
    [InlineData(-1, "NGN")]
    public void RejectAmountsTheProviderCannotRepresent(decimal amount, string currencyCode) =>
        Should.Throw<InvalidOperationException>(() => ProviderMinorUnits.FromAmount(amount, currencyCode, "Provider"));

    [Fact]
    public void RejectAnUnsupportedCurrencyInsteadOfGuessingItsPrecision() =>
        Should.Throw<InvalidOperationException>(() => ProviderMinorUnits.FromAmount(1500m, "KWD", "Provider"));

    [Fact]
    public void RejectAnAmountTooLargeForTheProviderInteger()
    {
        Should.Throw<InvalidOperationException>(() => ProviderMinorUnits.FromAmount(92_233_720_368_547_758.08m, "NGN", "Provider"));
        ProviderMinorUnits.FromAmount(92_233_720_368_547_758.07m, "NGN", "Provider").ShouldBe(long.MaxValue);
        Should.Throw<InvalidOperationException>(() => ProviderMinorUnits.FromAmount(decimal.MaxValue, "XOF", "Provider"));
    }
}
