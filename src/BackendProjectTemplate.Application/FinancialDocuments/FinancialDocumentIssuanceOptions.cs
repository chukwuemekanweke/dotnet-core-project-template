using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;

namespace BackendProjectTemplate.Application.FinancialDocuments;

/// <summary>
/// The project issuer profile used by tenants without their own settings. The Consumer (issuance) and Jobs
/// (reconciliation boundary) hosts bind the same section, so a deployment must give both the same values.
/// </summary>
public sealed class FinancialDocumentIssuanceOptions
{
    public const string SectionName = "FinancialDocuments:Issuance";

    public bool Enabled { get; set; }
    public DateTimeOffset? AutomaticIssuanceStartsAtUtc { get; set; }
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
    /// An enabled project fallback must be complete at startup, so a host never starts that would fail every eligible
    /// operation. A disabled fallback needs nothing else.
    /// </summary>
    public void Validate()
    {
        if (!Enabled)
        {
            return;
        }

        if (!AutomaticIssuanceStartsAtUtc.HasValue)
        {
            throw new InvalidOperationException($"{SectionName}:AutomaticIssuanceStartsAtUtc is required when issuance is enabled.");
        }

        if (!ExplicitNoTaxApproved)
        {
            throw new InvalidOperationException($"{SectionName}:ExplicitNoTaxApproved must be true when issuance is enabled.");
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
