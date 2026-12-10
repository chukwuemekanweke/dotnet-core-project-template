using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Specifications;

public sealed class InvoiceByTenantAndIdSpecification : Specification<Invoice>
{
    public InvoiceByTenantAndIdSpecification(Guid tenantId, Guid invoiceId)
    {
        Where(invoice => invoice.TenantId == tenantId && invoice.Id == invoiceId);
        AddInclude(invoice => invoice.Lines);
        EnableTracking();
    }
}
