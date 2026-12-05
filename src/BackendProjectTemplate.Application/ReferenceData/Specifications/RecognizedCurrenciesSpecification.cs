using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Application.ReferenceData.Specifications;

/// <summary>
/// Every currency the platform catalog recognizes (active or deactivated; soft-deleted rows are excluded by the
/// global filter), ordered by ISO code then id so the directory order is deterministic.
/// </summary>
public sealed class RecognizedCurrenciesSpecification : Specification<Currency>
{
    public RecognizedCurrenciesSpecification()
    {
        ApplyOrderBy(currency => currency.CurrencyCode);
        ApplyThenBy(currency => currency.Id);
    }
}
