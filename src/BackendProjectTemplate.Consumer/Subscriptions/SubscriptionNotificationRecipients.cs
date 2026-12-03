using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.Subscriptions;

/// <summary>
/// Resolves who receives subscription email: the stakeholder that owns the billing account, in the
/// subscription's tenant. Tenant-owned billing accounts have no individual recipient and get no email.
/// </summary>
public sealed class SubscriptionNotificationRecipients(
    IRepository<BillingAccount> billingAccountRepository,
    IRepository<SubscriptionPlan> planRepository,
    IStakeholderReadModelRepository stakeholderReadModelRepository)
{
    public async Task<StakeholderReadModel?> ResolveAsync(SubscriptionAggregate subscription, CancellationToken cancellationToken)
    {
        var billingAccount = await billingAccountRepository.GetByIdAsync(subscription.BillingAccountId, cancellationToken);
        if (billingAccount is null ||
            billingAccount.TenantId != subscription.TenantId ||
            billingAccount.StakeholderId is not Guid stakeholderId)
        {
            return null;
        }

        var stakeholder = await stakeholderReadModelRepository.GetByStakeholderIdAsync(stakeholderId, cancellationToken);
        return stakeholder?.TenantId == subscription.TenantId ? stakeholder : null;
    }

    public async Task<string?> GetPlanNameAsync(Guid planId, CancellationToken cancellationToken)
    {
        var plan = await planRepository.FirstOrDefaultAsync(new SubscriptionPlanByIdSpecification(planId), cancellationToken);
        return string.IsNullOrWhiteSpace(plan?.Name) ? null : plan.Name;
    }
}
