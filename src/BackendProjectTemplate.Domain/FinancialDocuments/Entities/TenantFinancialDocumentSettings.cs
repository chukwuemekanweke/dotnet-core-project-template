using BackendProjectTemplate.Domain.Common.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Entities;

public sealed class TenantFinancialDocumentSettings : Entity, IAggregateRoot
{
    private TenantFinancialDocumentSettings()
    {
    }

    private TenantFinancialDocumentSettings(
        Guid tenantId,
        bool enabled,
        DateTimeOffset automaticIssuanceStartsAtUtc,
        DocumentPartySnapshot issuer,
        bool explicitNoTaxApproved)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant id is required.", nameof(tenantId));
        }

        TenantId = tenantId;
        Enabled = enabled;
        AutomaticIssuanceStartsAtUtc = automaticIssuanceStartsAtUtc;
        Issuer = DocumentPartySnapshot.CopyOf(issuer);
        ExplicitNoTaxApproved = explicitNoTaxApproved;
    }

    public Guid TenantId { get; private set; }
    public bool Enabled { get; private set; }
    public DateTimeOffset AutomaticIssuanceStartsAtUtc { get; private set; }
    public DocumentPartySnapshot Issuer { get; private set; } = null!;
    public bool ExplicitNoTaxApproved { get; private set; }

    public static TenantFinancialDocumentSettings Create(
        Guid tenantId,
        bool enabled,
        DateTimeOffset automaticIssuanceStartsAtUtc,
        DocumentPartySnapshot issuer,
        bool explicitNoTaxApproved) =>
        new(tenantId, enabled, automaticIssuanceStartsAtUtc, issuer, explicitNoTaxApproved);
}
