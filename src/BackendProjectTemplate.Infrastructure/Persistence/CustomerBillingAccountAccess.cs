using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using Microsoft.EntityFrameworkCore;

namespace BackendProjectTemplate.Infrastructure.Persistence;

/// <summary>
/// The billing accounts an authenticated customer may read, as a composable database query. The requested tenant comes
/// from the <c>X-Tenant-Id</c> header, which is not proof of membership, so access additionally requires that the
/// stakeholder itself is persisted in that tenant. Within it the stakeholder may read its own stakeholder-owned accounts
/// and the tenant's organization (tenant-owned) accounts.
/// </summary>
internal static class CustomerBillingAccountAccess
{
    public static IQueryable<BillingAccount> Accessible(
        AppReadDbContext dbContext,
        Guid tenantId,
        Guid stakeholderId,
        BillingAccountOwnerType? ownerType = null)
    {
        var accounts = dbContext.BillingAccounts.AsNoTracking().Where(account =>
            account.TenantId == tenantId &&
            dbContext.Stakeholders.Any(stakeholder => stakeholder.Id == stakeholderId && stakeholder.TenantId == account.TenantId) &&
            (account.OwnerType == BillingAccountOwnerType.Tenant ||
                (account.OwnerType == BillingAccountOwnerType.Stakeholder && account.StakeholderId == stakeholderId)));
        return ownerType.HasValue
            ? accounts.Where(account => account.OwnerType == ownerType.Value)
            : accounts;
    }
}
