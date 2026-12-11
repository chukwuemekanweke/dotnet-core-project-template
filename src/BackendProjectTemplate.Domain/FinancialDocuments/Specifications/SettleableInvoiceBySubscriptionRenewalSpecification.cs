using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Specifications;

public sealed class SettleableInvoiceBySubscriptionRenewalSpecification : Specification<Invoice>
{
    public SettleableInvoiceBySubscriptionRenewalSpecification(Guid tenantId, Guid renewalId)
    {
        Where(invoice =>
            invoice.TenantId == tenantId &&
            invoice.SourceType == FinancialDocumentSourceType.SubscriptionRenewal &&
            invoice.SubscriptionRenewalId == renewalId &&
            (invoice.Status == InvoiceStatus.Issued ||
             invoice.Status == InvoiceStatus.Overdue ||
             invoice.Status == InvoiceStatus.Paid));
        EnableTracking();
    }
}
