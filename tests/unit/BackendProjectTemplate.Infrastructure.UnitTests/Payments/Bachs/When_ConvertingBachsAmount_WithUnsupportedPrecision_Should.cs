using BackendProjectTemplate.Infrastructure.Payments.Bachs;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Payments.Bachs;

public sealed class When_ConvertingBachsAmount_WithUnsupportedPrecision_Should
{
    [Theory]
    [InlineData(2500.505)]
    [InlineData(0.001)]
    public void RejectAmountsWithMoreThanTheCurrencyDecimalPlaces(decimal amount)
    {
        var action = () => BachsAmountConverter.FormatAmount(amount, "NGN");

        Should.Throw<InvalidOperationException>(action);
    }

    [Fact]
    public void RejectProviderAmountsWithUnsupportedPrecision()
    {
        Action action = () => BachsAmountConverter.ParseAmount("1500.505", "NGN");

        Should.Throw<InvalidOperationException>(action);
    }

    [Fact]
    public void RejectCurrenciesTheIntegrationDoesNotSupport()
    {
        Should.Throw<InvalidOperationException>(() => BachsAmountConverter.FormatAmount(1500m, "XOF"));
        Should.Throw<InvalidOperationException>(() => BachsAmountConverter.ParseAmount("1500", "XOF"));
    }
}
