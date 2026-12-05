using BackendProjectTemplate.Application.ReferenceData.Specifications;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Application.ReferenceData.Features.GetCurrencies;

/// <summary>
/// Lists every recognized currency, including deactivated ones, so reporting pickers can resolve currencies
/// that only appear in history. The minor-unit exponent comes from <see cref="CurrencyMinorUnits"/>, the single
/// authoritative table; codes it does not know are reported with a <see langword="null"/> exponent.
/// The catalog is small and its active flag must not go stale, so the list is read on every request rather
/// than cached.
/// </summary>
public sealed class GetCurrenciesHandler(IReadRepository<Currency> currencies)
{
    public async Task<IReadOnlyList<GetCurrenciesResponse>> HandleAsync(CancellationToken cancellationToken) =>
        (await currencies.ListAsync(new RecognizedCurrenciesSpecification(), cancellationToken))
            .Select(currency => new GetCurrenciesResponse(
                currency.Id,
                currency.CurrencyCode,
                currency.CurrencyName,
                CurrencyMinorUnits.TryGetExponent(currency.CurrencyCode, out var exponent) ? exponent : null,
                currency.IsActive))
            .ToArray();
}
