using BackendProjectTemplate.Infrastructure.Payments.Bachs;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Payments.Bachs;

/// <summary>
/// Bachs takes and returns decimal strings in the currency's actual value, which is also the platform's
/// representation: values cross the boundary unchanged, never multiplied or divided by 100.
/// </summary>
public sealed class When_ConvertingBachsAmount_WithActualCurrencyAmounts_Should
{
    [Theory]
    [InlineData(1500.50, "NGN", "1500.50")]
    [InlineData(1500.5, "NGN", "1500.50")]
    [InlineData(15000, "NGN", "15000.00")]
    [InlineData(25.99, "USD", "25.99")]
    public void FormatTheAmountWithoutRescaling(decimal amount, string currencyCode, string expected) =>
        BachsAmountConverter.FormatAmount(amount, currencyCode).ShouldBe(expected);

    [Theory]
    [InlineData("1500.50", "NGN", 1500.50)]
    [InlineData("1500.5", "NGN", 1500.50)]
    [InlineData("25.99", "usd", 25.99)]
    [InlineData("15000", "NGN", 15000)]
    public void ParseTheProviderAmountWithoutRescaling(string providerAmount, string currencyCode, decimal expected) =>
        BachsAmountConverter.ParseAmount(providerAmount, currencyCode).ShouldBe(expected);

    [Fact]
    public void RoundTripAnAmountExactly()
    {
        const decimal amount = 1500.50m;

        BachsAmountConverter.ParseAmount(BachsAmountConverter.FormatAmount(amount, "NGN"), "NGN").ShouldBe(amount);
    }
}
