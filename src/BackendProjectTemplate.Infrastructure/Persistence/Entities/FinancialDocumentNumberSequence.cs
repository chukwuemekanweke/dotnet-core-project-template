using BackendProjectTemplate.Domain.FinancialDocuments;

namespace BackendProjectTemplate.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence counter with a natural composite identity. It deliberately does not inherit the domain
/// Entity base because it has no aggregate identity, auditing, or soft-delete lifecycle.
/// </summary>
public sealed class FinancialDocumentNumberSequence
{
    private FinancialDocumentNumberSequence()
    {
    }

    private FinancialDocumentNumberSequence(
        Guid tenantId,
        FinancialDocumentType documentType,
        string series)
    {
        TenantId = tenantId;
        DocumentType = documentType;
        Series = FinancialDocumentNumbers.NormalizeSeries(series);
        LastAllocatedValue = 1;
    }

    public Guid TenantId { get; private set; }
    public FinancialDocumentType DocumentType { get; private set; }
    public string Series { get; private set; } = string.Empty;
    public long LastAllocatedValue { get; private set; }
    public uint RowVersion { get; private set; }

    public static FinancialDocumentNumberSequence Create(
        Guid tenantId,
        FinancialDocumentType documentType,
        string series) =>
        tenantId != Guid.Empty
            ? new FinancialDocumentNumberSequence(tenantId, documentType, series)
            : throw new ArgumentException("Tenant id is required.", nameof(tenantId));

    public long Increment() => LastAllocatedValue = checked(LastAllocatedValue + 1);
}
