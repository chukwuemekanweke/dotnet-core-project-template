using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Domain.Payments.Specifications;

public sealed class BillingAccountByTenantAndIdSpecification : Specification<BillingAccount>
{
    public BillingAccountByTenantAndIdSpecification(Guid tenantId, Guid billingAccountId)
    {
        Where(account => account.TenantId == tenantId && account.Id == billingAccountId);
    }
}
