using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Common.Money;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// A currency snapshot proven against authoritative reference data: the persisted <see cref="Currency"/> row
/// supplies id and code, and <see cref="CurrencyPrecision"/> supplies its decimal places. Documents never
/// accept a caller-supplied id/code/precision triple.
/// </summary>
public sealed class FinancialDocumentCurrency
{
    private FinancialDocumentCurrency(Guid currencyId, string currencyCode, byte decimalPlaces)
    {
        CurrencyId = currencyId;
        CurrencyCode = currencyCode;
        DecimalPlaces = decimalPlaces;
    }

    public Guid CurrencyId { get; }
    public string CurrencyCode { get; }
    public byte DecimalPlaces { get; }

    public static FinancialDocumentCurrency FromReferenceData(Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        var code = currency.CurrencyCode.Trim().ToUpperInvariant();
        if (currency.Id == Guid.Empty || code.Length != 3 || !code.All(char.IsAsciiLetterUpper))
        {
            throw new AggregateStateException($"Currency '{currency.Id}' does not have a valid ISO 4217 code.");
        }

        if (!CurrencyPrecision.TryGetDecimalPlaces(code, out var decimalPlaces) ||
            decimalPlaces < 0 ||
            decimalPlaces > FinancialDocumentMoney.MaximumCurrencyDecimalPlaces)
        {
            throw new AggregateStateException($"Currency '{code}' has no supported decimal precision.");
        }

        return new FinancialDocumentCurrency(currency.Id, code, (byte)decimalPlaces);
    }

    public bool Matches(Guid currencyId, string currencyCode, byte decimalPlaces) =>
        CurrencyId == currencyId &&
        string.Equals(CurrencyCode, currencyCode, StringComparison.Ordinal) &&
        DecimalPlaces == decimalPlaces;
}
