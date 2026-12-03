using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Domain.UnitTests.Common.Formatting;

public sealed class When_FormattingMinorUnitAmounts_Should
{
    [Theory]
    [InlineData(1_500_000, "NGN", "en", "NGN 15,000.00")]
    [InlineData(1_500_000, "ngn", "fr", "NGN 15 000,00")]
    [InlineData(2_500, "XOF", "en", "XOF 2,500")]
    public void ConvertMinorUnitsUsingTheCurrencyExponent(decimal minorUnits, string currency, string language, string expected)
    {
        CurrencyMinorUnits.TryFormat(minorUnits, currency, language, out var formatted).ShouldBeTrue();
        formatted.ShouldBe(expected);
    }

    [Theory]
    [InlineData(100, "XYZ")]
    [InlineData(100, null)]
    [InlineData(10.5, "NGN")]
    [InlineData(-1, "NGN")]
    public void RefuseAmountsItCannotDisplayFaithfully(decimal minorUnits, string? currency)
    {
        CurrencyMinorUnits.TryFormat(minorUnits, currency, "en", out var formatted).ShouldBeFalse();
        formatted.ShouldBeEmpty();
    }
}
