using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Specifications;

public sealed class InvoiceBySubscriptionRenewalSpecification : Specification<Invoice>
{
    public InvoiceBySubscriptionRenewalSpecification(Guid tenantId, Guid renewalId)
    {
        Where(invoice => invoice.TenantId == tenantId && invoice.SubscriptionRenewalId == renewalId);
        AddInclude(invoice => invoice.Lines);
        EnableTracking();
    }
}
