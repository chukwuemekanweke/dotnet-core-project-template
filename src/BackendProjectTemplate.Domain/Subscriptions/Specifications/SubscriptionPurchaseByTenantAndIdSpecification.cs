using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Subscriptions.Entities;

namespace BackendProjectTemplate.Domain.Subscriptions.Specifications;

public sealed class SubscriptionPurchaseByTenantAndIdSpecification : Specification<SubscriptionPurchase>
{
    public SubscriptionPurchaseByTenantAndIdSpecification(Guid tenantId, Guid subscriptionPurchaseId)
    {
        Where(purchase => purchase.TenantId == tenantId && purchase.Id == subscriptionPurchaseId);
    }
}
