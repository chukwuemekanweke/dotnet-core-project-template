using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Domain.Payments.Specifications;

public sealed class PaymentTransactionByTenantAndIdSpecification : Specification<PaymentTransaction>
{
    public PaymentTransactionByTenantAndIdSpecification(Guid tenantId, Guid paymentTransactionId)
    {
        Where(payment => payment.TenantId == tenantId && payment.Id == paymentTransactionId);
    }
}
