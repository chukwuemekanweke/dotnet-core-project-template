namespace BackendProjectTemplate.Domain.FinancialDocuments;

public interface IFinancialDocumentNumberAllocator
{
    Task<long> AllocateAsync(
        Guid tenantId,
        FinancialDocumentType documentType,
        string series,
        CancellationToken cancellationToken = default);
}
