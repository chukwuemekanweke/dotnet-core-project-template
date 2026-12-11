using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Specifications;

public sealed class FinancialDocumentReconciliationRequestsBySourceSpecification
    : Specification<FinancialDocumentReconciliationRequest>
{
    public FinancialDocumentReconciliationRequestsBySourceSpecification(
        FinancialDocumentReconciliationOperation operation,
        IReadOnlyCollection<Guid> sourceIds) =>
        Where(request => request.Operation == operation && sourceIds.Contains(request.SourceId));
}
