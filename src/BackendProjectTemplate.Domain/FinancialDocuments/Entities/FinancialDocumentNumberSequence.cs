namespace BackendProjectTemplate.Domain.FinancialDocuments.Entities;

public sealed class FinancialDocumentNumberSequence
{
    private FinancialDocumentNumberSequence()
    {
    }

    public Guid TenantId { get; private set; }
    public FinancialDocumentType DocumentType { get; private set; }
    public string Series { get; private set; } = string.Empty;
    public long LastAllocatedValue { get; private set; }
}
