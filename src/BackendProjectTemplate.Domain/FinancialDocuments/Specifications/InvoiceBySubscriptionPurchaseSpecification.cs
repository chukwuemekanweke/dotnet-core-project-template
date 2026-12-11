using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Specifications;

public sealed class InvoiceBySubscriptionPurchaseSpecification : Specification<Invoice>
{
    public InvoiceBySubscriptionPurchaseSpecification(Guid tenantId, Guid purchaseId)
    {
        Where(invoice => invoice.TenantId == tenantId && invoice.SubscriptionPurchaseId == purchaseId);
        AddInclude(invoice => invoice.Lines);
        EnableTracking();
    }
}
