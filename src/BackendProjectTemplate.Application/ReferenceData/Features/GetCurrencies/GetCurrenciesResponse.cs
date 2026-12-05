namespace BackendProjectTemplate.Application.ReferenceData.Features.GetCurrencies;

/// <param name="CurrencyId">Stable currency id, the value analytics and payment filters accept as <c>currencyId</c>.</param>
/// <param name="CurrencyCode">Upper-case ISO 4217 alphabetic code.</param>
/// <param name="Name">Platform display name from the currency catalog.</param>
/// <param name="MinorUnitExponent">
/// ISO 4217 minor-unit exponent from the platform's authoritative table (for example 2 for NGN, 0 for XOF);
/// <see langword="null"/> when the platform has no authoritative exponent for the code. Never guess a default.
/// </param>
/// <param name="IsActive">
/// The catalog's own platform-level active flag. It is not payment eligibility: payment availability also
/// depends on country mappings and provider configurations.
/// </param>
public sealed record GetCurrenciesResponse(
    Guid CurrencyId,
    string CurrencyCode,
    string Name,
    int? MinorUnitExponent,
    bool IsActive);
