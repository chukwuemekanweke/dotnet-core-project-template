using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Specifications;

/// <summary>The issued, overdue or paid (never draft or void) invoice documenting a subscription purchase.</summary>
public sealed class SettleableInvoiceBySubscriptionPurchaseSpecification : Specification<Invoice>
{
    public SettleableInvoiceBySubscriptionPurchaseSpecification(Guid tenantId, Guid subscriptionPurchaseId)
    {
        Where(invoice =>
            invoice.TenantId == tenantId &&
            invoice.SourceType == FinancialDocumentSourceType.SubscriptionPurchase &&
            invoice.SubscriptionPurchaseId == subscriptionPurchaseId &&
            (invoice.Status == InvoiceStatus.Issued ||
             invoice.Status == InvoiceStatus.Overdue ||
             invoice.Status == InvoiceStatus.Paid));
        EnableTracking();
    }
}
