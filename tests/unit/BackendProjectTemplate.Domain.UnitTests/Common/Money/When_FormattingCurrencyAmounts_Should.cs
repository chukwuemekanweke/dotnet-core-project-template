using BackendProjectTemplate.Domain.Common.Money;

namespace BackendProjectTemplate.Domain.UnitTests.Common.Money;

public sealed class When_FormattingCurrencyAmounts_Should
{
    [Theory]
    [InlineData(1500.50, "NGN", "en", "NGN 1,500.50")]
    [InlineData(15000, "NGN", "en", "NGN 15,000.00")]
    [InlineData(15000, "ngn", "fr", "NGN 15\u202F000,00")]
    [InlineData(25.99, "USD", "en", "USD 25.99")]
    [InlineData(2500, "XOF", "en", "XOF 2,500")]
    public void DisplayTheActualAmountWithoutRescaling(decimal amount, string currency, string language, string expected)
    {
        CurrencyPrecision.TryFormat(amount, currency, language, out var formatted).ShouldBeTrue();
        formatted.ShouldBe(expected);
    }

    [Theory]
    [InlineData(100, "XYZ")]
    [InlineData(100, null)]
    [InlineData(10.005, "NGN")]
    [InlineData(10.5, "XOF")]
    [InlineData(-1, "NGN")]
    public void RefuseAmountsItCannotDisplayFaithfully(decimal amount, string? currency)
    {
        CurrencyPrecision.TryFormat(amount, currency, "en", out var formatted).ShouldBeFalse();
        formatted.ShouldBeEmpty();
    }
}
