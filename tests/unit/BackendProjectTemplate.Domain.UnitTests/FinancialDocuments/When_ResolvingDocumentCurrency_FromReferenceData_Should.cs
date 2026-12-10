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
        naira.MinorUnitExponent.ShouldBe((byte)2);
        cfa.MinorUnitExponent.ShouldBe((byte)0);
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
        Should.Throw<ArgumentOutOfRangeException>(() => FinancialDocumentMoney.ValidateCurrencyExponent(5));
    }

    [Fact]
    public void RejectFractionalMinorUnitPayments()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => FinancialDocumentMoney.FromWholeMinorUnits(100.5m, 2));
        FinancialDocumentMoney.FromWholeMinorUnits(12_345m, 2).ShouldBe(123.45m);
        FinancialDocumentMoney.FromWholeMinorUnits(12_345m, 0).ShouldBe(12_345m);
    }
}
