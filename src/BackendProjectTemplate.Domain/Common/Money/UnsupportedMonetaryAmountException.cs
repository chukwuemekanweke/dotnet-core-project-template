namespace BackendProjectTemplate.Domain.Common.Money;

/// <summary>
/// A requested amount that its currency cannot represent: too many decimal places, out of range, or a currency with
/// no supported precision. It is a client input error, never rounded away.
/// </summary>
public sealed class UnsupportedMonetaryAmountException(string fieldName, string message) : Exception(message)
{
    public string FieldName { get; } = fieldName;
}
