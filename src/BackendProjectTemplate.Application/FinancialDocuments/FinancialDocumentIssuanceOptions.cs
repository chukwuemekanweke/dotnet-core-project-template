namespace BackendProjectTemplate.Application.FinancialDocuments;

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
}
