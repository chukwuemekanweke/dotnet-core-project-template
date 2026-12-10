using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// A currency snapshot proven against authoritative reference data: the persisted <see cref="Currency"/> row
/// supplies id and code, and <see cref="CurrencyMinorUnits"/> supplies the ISO 4217 exponent. Documents never
/// accept a caller-supplied id/code/exponent triple.
/// </summary>
public sealed class FinancialDocumentCurrency
{
    private FinancialDocumentCurrency(Guid currencyId, string currencyCode, byte minorUnitExponent)
    {
        CurrencyId = currencyId;
        CurrencyCode = currencyCode;
        MinorUnitExponent = minorUnitExponent;
    }

    public Guid CurrencyId { get; }
    public string CurrencyCode { get; }
    public byte MinorUnitExponent { get; }

    public static FinancialDocumentCurrency FromReferenceData(Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        var code = currency.CurrencyCode.Trim().ToUpperInvariant();
        if (currency.Id == Guid.Empty || code.Length != 3 || !code.All(char.IsAsciiLetterUpper))
        {
            throw new AggregateStateException($"Currency '{currency.Id}' does not have a valid ISO 4217 code.");
        }

        if (!CurrencyMinorUnits.TryGetExponent(code, out var exponent) ||
            exponent < 0 ||
            exponent > FinancialDocumentMoney.MaximumCurrencyExponent)
        {
            throw new AggregateStateException($"Currency '{code}' has no supported minor-unit exponent.");
        }

        return new FinancialDocumentCurrency(currency.Id, code, (byte)exponent);
    }

    public bool Matches(Guid currencyId, string currencyCode, byte minorUnitExponent) =>
        CurrencyId == currencyId &&
        string.Equals(CurrencyCode, currencyCode, StringComparison.Ordinal) &&
        MinorUnitExponent == minorUnitExponent;
}
