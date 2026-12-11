namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>A persisted issuer or recipient snapshot, without its internal owner id.</summary>
public sealed record DocumentPartyReadModel(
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
