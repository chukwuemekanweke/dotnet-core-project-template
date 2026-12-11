using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// Who is reading financial documents. A customer scope limits every query, in the database, to the billing accounts the
/// authenticated stakeholder may access inside its own persisted tenant: its own stakeholder-owned accounts and its
/// tenant's organization account. The administrative scope is cross-tenant; it is granted only by permission policies.
/// </summary>
public sealed class FinancialDocumentAccessScope
{
    private FinancialDocumentAccessScope(Guid? tenantId, Guid? stakeholderId, BillingAccountOwnerType? ownerType)
    {
        CustomerTenantId = tenantId;
        CustomerStakeholderId = stakeholderId;
        CustomerOwnerType = ownerType;
    }

    public static FinancialDocumentAccessScope Administrative { get; } = new(null, null, null);

    public Guid? CustomerTenantId { get; }
    public Guid? CustomerStakeholderId { get; }

    /// <summary>Optionally narrows a customer to one ownership context; it never widens access.</summary>
    public BillingAccountOwnerType? CustomerOwnerType { get; }

    public bool IsAdministrative => CustomerStakeholderId is null;

    public static FinancialDocumentAccessScope ForCustomer(
        Guid tenantId,
        Guid stakeholderId,
        BillingAccountOwnerType? ownerType = null)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A customer scope requires a tenant.", nameof(tenantId));
        }

        if (stakeholderId == Guid.Empty)
        {
            throw new ArgumentException("A customer scope requires a stakeholder.", nameof(stakeholderId));
        }

        return new FinancialDocumentAccessScope(tenantId, stakeholderId, ownerType);
    }
}
