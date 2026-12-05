using BackendProjectTemplate.Application.ReferenceData.Features.GetCurrencies;
using BackendProjectTemplate.Application.ReferenceData.Specifications;
using BackendProjectTemplate.Domain.Payments.Entities;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.ReferenceData.GetCurrencies;

public sealed class When_GettingCurrencies_WithRecognizedCatalog_Should
{
    [Fact]
    public async Task MapAuthoritativeExponentsKeepDeactivatedCurrenciesAndNeverGuessUnknownExponents()
    {
        var naira = Currency.Create("ngn", "Naira", true);
        var franc = Currency.Create("XOF", "West African CFA franc", true);
        var retired = Currency.Create("GBP", "Pound Sterling", false);
        var unknown = Currency.Create("ZZQ", "Unlisted Currency", true);
        var repository = Substitute.For<IReadRepository<Currency>>();
        repository.ListAsync(Arg.Any<RecognizedCurrenciesSpecification>(), Arg.Any<CancellationToken>())
            .Returns([retired, naira, franc, unknown]);

        var result = await new GetCurrenciesHandler(repository).HandleAsync(CancellationToken.None);

        // The repository applies the specification's ordering; the handler preserves it.
        result.ShouldBe(
        [
            new GetCurrenciesResponse(retired.Id, "GBP", "Pound Sterling", 2, false),
            new GetCurrenciesResponse(naira.Id, "NGN", "Naira", 2, true),
            new GetCurrenciesResponse(franc.Id, "XOF", "West African CFA franc", 0, true),
            new GetCurrenciesResponse(unknown.Id, "ZZQ", "Unlisted Currency", null, true)
        ]);
    }

    [Fact]
    public async Task ReturnAnEmptyListWhenTheCatalogIsEmpty()
    {
        var repository = Substitute.For<IReadRepository<Currency>>();
        repository.ListAsync(Arg.Any<RecognizedCurrenciesSpecification>(), Arg.Any<CancellationToken>())
            .Returns([]);

        var result = await new GetCurrenciesHandler(repository).HandleAsync(CancellationToken.None);

        result.ShouldBeEmpty();
    }

    [Fact]
    public void OrderByCodeThenIdWithoutFilteringDeactivatedCurrencies()
    {
        var specification = new RecognizedCurrenciesSpecification();

        specification.Criteria.ShouldBeNull();
        specification.OrderBy.ShouldNotBeNull();
        specification.ThenBy.ShouldNotBeNull();
        specification.OrderBy.Body.ToString().ShouldContain(nameof(Currency.CurrencyCode));
        specification.AsNoTracking.ShouldBeTrue();
    }
}
