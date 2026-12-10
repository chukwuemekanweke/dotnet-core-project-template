using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Specifications;

public sealed class ReceiptBySourceSpecification : Specification<Receipt>
{
    public ReceiptBySourceSpecification(
        Guid tenantId,
        FinancialDocumentSourceType sourceType,
        string sourceIdentity,
        string issuancePurpose)
    {
        var normalizedSource = sourceIdentity.Trim();
        var normalizedPurpose = issuancePurpose.Trim().ToUpperInvariant();
        Where(receipt =>
            receipt.TenantId == tenantId &&
            receipt.SourceType == sourceType &&
            receipt.SourceIdentity == normalizedSource &&
            receipt.IssuancePurpose == normalizedPurpose);
    }
}
