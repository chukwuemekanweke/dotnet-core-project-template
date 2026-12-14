using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;

namespace BackendProjectTemplate.Application.FinancialDocuments;

/// <summary>
/// The always-enabled project issuer profile used by tenants without their own settings. Consumer and Jobs bind and
/// validate the same section so an incomplete deployment fails at startup.
/// </summary>
public sealed class FinancialDocumentIssuanceOptions
{
    public const string SectionName = "FinancialDocuments:Issuance";

    public string? IssuerName { get; set; }
    public string? IssuerCountryCode { get; set; }
    public string? IssuerAddressLine1 { get; set; }
    public string? IssuerAddressLine2 { get; set; }
    public string? IssuerCity { get; set; }
    public string? IssuerRegion { get; set; }
    public string? IssuerPostalCode { get; set; }
    public string? IssuerEmail { get; set; }
    public string? IssuerPhone { get; set; }
    public string? IssuerTaxIdentifier { get; set; }
    public bool ExplicitNoTaxApproved { get; set; }

    /// <summary>
    /// The project fallback must be complete at startup, so a host never starts that would fail every operation for a
    /// tenant without its own settings.
    /// </summary>
    public void Validate()
    {
        if (!ExplicitNoTaxApproved)
        {
            throw new InvalidOperationException($"{SectionName}:ExplicitNoTaxApproved must be true.");
        }

        try
        {
            CreateIssuer();
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException($"{SectionName} has an invalid issuer profile: {exception.Message}", exception);
        }
    }

    public DocumentPartySnapshot CreateIssuer() =>
        DocumentPartySnapshot.Create(
            IssuerName ?? string.Empty,
            IssuerCountryCode ?? string.Empty,
            IssuerAddressLine1,
            IssuerAddressLine2,
            IssuerCity,
            IssuerRegion,
            IssuerPostalCode,
            IssuerEmail,
            IssuerPhone,
            IssuerTaxIdentifier);
}
