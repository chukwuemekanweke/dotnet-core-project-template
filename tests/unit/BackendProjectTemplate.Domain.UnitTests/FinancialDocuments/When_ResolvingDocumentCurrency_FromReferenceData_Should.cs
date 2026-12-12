using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_ResolvingDocumentCurrency_FromReferenceData_Should
{
    [Fact]
    public void UseAuthoritativeIsoExponents()
    {
        var naira = FinancialDocumentCurrency.FromReferenceData(Currency.Create("ngn", "Naira", true));
        var cfa = FinancialDocumentCurrency.FromReferenceData(Currency.Create("XOF", "CFA franc", true));

        naira.CurrencyCode.ShouldBe("NGN");
        naira.DecimalPlaces.ShouldBe((byte)2);
        cfa.DecimalPlaces.ShouldBe((byte)0);
        naira.Matches(naira.CurrencyId, "NGN", 2).ShouldBeTrue();
        naira.Matches(naira.CurrencyId, "NGN", 0).ShouldBeFalse();
        naira.Matches(naira.CurrencyId, "USD", 2).ShouldBeFalse();
        naira.Matches(Guid.CreateVersion7(), "NGN", 2).ShouldBeFalse();
    }

    [Fact]
    public void RejectCurrenciesWithoutASupportedExponent()
    {
        Should.Throw<AggregateStateException>(() => FinancialDocumentCurrency.FromReferenceData(Currency.Create("TST", "Test", true)));
        Should.Throw<AggregateStateException>(() => FinancialDocumentCurrency.FromReferenceData(Currency.Create("NG1", "Bad", true)));
        Should.Throw<ArgumentOutOfRangeException>(() => FinancialDocumentMoney.ValidateCurrencyDecimalPlaces(5));
    }

    [Fact]
    public void KeepSourceAmountsAsActualCurrencyValues()
    {
        FinancialDocumentMoney.FromSourceAmount(1_500.50m, 2, "amount").ShouldBe(1_500.50m);
        FinancialDocumentMoney.FromSourceAmount(1_500m, 0, "amount").ShouldBe(1_500m);
        Should.Throw<ArgumentOutOfRangeException>(() => FinancialDocumentMoney.FromSourceAmount(1_500.505m, 2, "amount"));
        Should.Throw<ArgumentOutOfRangeException>(() => FinancialDocumentMoney.FromSourceAmount(1_500.5m, 0, "amount"));
        Should.Throw<ArgumentOutOfRangeException>(() => FinancialDocumentMoney.FromSourceAmount(0m, 2, "amount"));
    }
}
