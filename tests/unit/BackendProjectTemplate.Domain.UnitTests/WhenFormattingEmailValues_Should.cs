using BackendProjectTemplate.Domain.Common.Formatting;

namespace BackendProjectTemplate.Domain.UnitTests;

public sealed class WhenFormattingEmailValues_Should
{
    private static readonly DateTimeOffset Value = new(2026, 12, 3, 19, 45, 0, TimeSpan.Zero);

    [Fact]
    public void RenderAbsoluteEnglishAndFrenchDates()
    {
        EmailValueFormatter.FormatDateTime(Value, "en").ShouldBe("3 Dec 2026 · 19:45 UTC");
        EmailValueFormatter.FormatDateTime(Value, "fr").ShouldBe("3 déc. 2026 · 19:45 UTC");
        EmailValueFormatter.FormatDate(Value, "en").ShouldBe("3 Dec 2026");
        EmailValueFormatter.FormatDate(Value, "fr").ShouldBe("3 déc. 2026");
    }

    [Fact]
    public void RenderMoneyWithIsoCurrencyAndLocaleSeparators()
    {
        EmailValueFormatter.FormatMoney(1234.5m, "usd", "en").ShouldBe("USD 1,234.50");
        EmailValueFormatter.FormatMoney(1234.5m, "eur", "fr").ShouldBe("EUR 1 234,50");
    }

    [Fact]
    public void RejectInvalidCurrencyMetadata()
    {
        Should.Throw<ArgumentException>(() => EmailValueFormatter.FormatMoney(10m, "dollars", "en"));
        Should.Throw<ArgumentOutOfRangeException>(() => EmailValueFormatter.FormatMoney(10m, "USD", "en", 5));
    }
}
