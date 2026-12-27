namespace BackendProjectTemplate.Domain.Subscriptions;

/// <summary>
/// Serializes entitlement mutations for one billing account. Callers must hold a database transaction for the
/// lifetime of the acquired lock so the overlap check and the resulting write remain one atomic operation.
/// </summary>
public interface ISubscriptionEntitlementLock
{
    Task AcquireAsync(Guid billingAccountId, CancellationToken cancellationToken);
}
