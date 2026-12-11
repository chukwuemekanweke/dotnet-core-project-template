namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>The issuer or recipient exactly as snapshotted on the document when it was created.</summary>
public sealed record DocumentPartyResponse(
    string Name,
    string? AddressLine1,
    string? AddressLine2,
    string? City,
    string? Region,
    string? PostalCode,
    string CountryCode,
    string? Email,
    string? Phone,
    string? TaxIdentifier);
