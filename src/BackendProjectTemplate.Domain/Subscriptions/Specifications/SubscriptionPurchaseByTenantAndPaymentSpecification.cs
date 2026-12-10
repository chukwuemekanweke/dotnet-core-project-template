using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Subscriptions.Entities;

namespace BackendProjectTemplate.Domain.Subscriptions.Specifications;

public sealed class SubscriptionPurchaseByTenantAndPaymentSpecification : Specification<SubscriptionPurchase>
{
    public SubscriptionPurchaseByTenantAndPaymentSpecification(Guid tenantId, Guid paymentTransactionId)
    {
        Where(purchase => purchase.TenantId == tenantId && purchase.PaymentTransactionId == paymentTransactionId);
    }
}
