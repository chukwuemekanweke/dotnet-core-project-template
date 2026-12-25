using BackendProjectTemplate.Domain.Common.Entities;
using BackendProjectTemplate.Domain.Common.Exceptions;

namespace BackendProjectTemplate.Domain.Subscriptions.Entities;

public sealed class SubscriptionRenewal : Entity, IAggregateRoot
{
    private readonly List<SubscriptionRenewalAttempt> _attempts = [];

    private SubscriptionRenewal()
    {
    }

    private SubscriptionRenewal(
        Guid subscriptionId,
        Guid tenantId,
        Guid billingAccountId,
        Guid payerStakeholderId,
        Guid payerSourcePaymentTransactionId,
        string planCode,
        string? planName,
        DateTimeOffset targetPeriodStartUtc,
        DateTimeOffset targetPeriodEndUtc,
        decimal expectedPrice,
        Guid currencyId,
        BillingInterval billingInterval,
        DateTimeOffset createdAtUtc,
        TimeSpan collectionGracePeriod)
    {
        if (targetPeriodEndUtc <= targetPeriodStartUtc)
        {
            throw new ArgumentException("Renewal period end must be after its start.", nameof(targetPeriodEndUtc));
        }

        if (collectionGracePeriod <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(collectionGracePeriod), "The renewal grace period must be positive.");
        }

        SubscriptionId = subscriptionId;
        TenantId = tenantId;
        BillingAccountId = billingAccountId;
        PayerStakeholderId = payerStakeholderId != Guid.Empty
            ? payerStakeholderId
            : throw new ArgumentException("Payer stakeholder id is required.", nameof(payerStakeholderId));
        PayerSourcePaymentTransactionId = payerSourcePaymentTransactionId != Guid.Empty
            ? payerSourcePaymentTransactionId
            : throw new ArgumentException("Payer source payment transaction id is required.", nameof(payerSourcePaymentTransactionId));
        PlanCode = planCode;
        PlanName = planName;
        TargetPeriodStartUtc = targetPeriodStartUtc;
        TargetPeriodEndUtc = targetPeriodEndUtc;
        ExpectedPrice = expectedPrice;
        CurrencyId = currencyId;
        BillingInterval = billingInterval;
        Status = SubscriptionRenewalStatus.Pending;
        CreatedAtUtc = createdAtUtc;
        CollectionDeadlineUtc = targetPeriodStartUtc.Add(collectionGracePeriod);
    }

    public Guid SubscriptionId { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid BillingAccountId { get; private set; }
    /// <summary>
    /// The payer identity captured when this renewal obligation is created. It must not be reconstructed from the
    /// subscription's mutable last-successful-payment pointer during delayed invoice processing.
    /// </summary>
    public Guid PayerStakeholderId { get; private set; }
    /// <summary>
    /// The successful payment whose payer identity and recurring authorization are authoritative for this renewal.
    /// This reference remains stable after the subscription records later successful payments.
    /// </summary>
    public Guid PayerSourcePaymentTransactionId { get; private set; }
    public string? PlanCode { get; private set; }
    public string? PlanName { get; private set; }
    public DateTimeOffset TargetPeriodStartUtc { get; private set; }
    public DateTimeOffset TargetPeriodEndUtc { get; private set; }
    public decimal ExpectedPrice { get; private set; }
    public Guid CurrencyId { get; private set; }
    public BillingInterval BillingInterval { get; private set; }
    public SubscriptionRenewalStatus Status { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? NextRetryAtUtc { get; private set; }

    /// <summary>
    /// End of the renewal grace period, fixed when the renewal obligation is created: collection stops and the
    /// subscription expires here, and it is the renewal invoice's immutable due date. Null only for renewals created
    /// before the deadline was persisted.
    /// </summary>
    public DateTimeOffset? CollectionDeadlineUtc { get; private set; }
    public int ReminderSequenceSent { get; private set; }
    public uint RowVersion { get; private set; }
    public IReadOnlyCollection<SubscriptionRenewalAttempt> Attempts => _attempts;

    public static SubscriptionRenewal Create(
        Subscription subscription,
        SubscriptionPeriod currentPeriod,
        Guid payerStakeholderId,
        DateTimeOffset createdAtUtc,
        TimeSpan collectionGracePeriod,
        SubscriptionPlan? planAtRenewal = null)
    {
        if (subscription.Id != currentPeriod.SubscriptionId || subscription.CurrentPeriodEndUtc != currentPeriod.PeriodEndUtc)
        {
            throw new AggregateStateException("The current subscription period does not match the renewal boundary.");
        }

        var targetEndUtc = currentPeriod.BillingInterval switch
        {
            BillingInterval.Monthly => currentPeriod.PeriodEndUtc.AddMonths(1),
            BillingInterval.Yearly => currentPeriod.PeriodEndUtc.AddYears(1),
            _ => throw new AggregateStateException("The billing interval is not supported for renewal.")
        };

        var planName = currentPeriod.PlanName;
        if (planName is null && planAtRenewal is not null &&
            planAtRenewal.Id == currentPeriod.PlanId && planAtRenewal.Code == currentPeriod.PlanCode)
        {
            planName = planAtRenewal.Name;
        }

        return new SubscriptionRenewal(
            subscription.Id,
            subscription.TenantId,
            subscription.BillingAccountId,
            payerStakeholderId,
            currentPeriod.PaymentTransactionId
                ?? throw new AggregateStateException("A paid period is required to establish renewal payer identity."),
            currentPeriod.PlanCode,
            planName,
            currentPeriod.PeriodEndUtc,
            targetEndUtc,
            currentPeriod.Price,
            currentPeriod.CurrencyId,
            currentPeriod.BillingInterval,
            createdAtUtc,
            collectionGracePeriod);
    }

    public void MarkAwaitingAuthorization() => Status = SubscriptionRenewalStatus.AwaitingAuthorization;

    public SubscriptionRenewalAttempt StartAttempt(
        Guid recurringAuthorizationId,
        Guid paymentTransactionId,
        string providerIdempotencyKey,
        DateTimeOffset createdAtUtc,
        TimeSpan? legacyGracePeriod = null)
    {
        if (Status is SubscriptionRenewalStatus.Fulfilled or
            SubscriptionRenewalStatus.FulfillmentBlocked or
            SubscriptionRenewalStatus.Cancelled or
            SubscriptionRenewalStatus.Exhausted)
        {
            throw new AggregateStateException($"Renewal '{Id}' is no longer eligible for another payment attempt.");
        }

        if (HasCollectionEnded(createdAtUtc, legacyGracePeriod))
        {
            throw new AggregateStateException($"Renewal '{Id}' has reached its collection deadline.");
        }

        if (_attempts.Any(attempt => attempt.Status is
                SubscriptionRenewalAttemptStatus.Pending or
                SubscriptionRenewalAttemptStatus.Submitted or
                SubscriptionRenewalAttemptStatus.Unknown))
        {
            throw new AggregateStateException($"Renewal '{Id}' already has an unresolved payment attempt.");
        }

        var attempt = new SubscriptionRenewalAttempt(
            Id,
            _attempts.Count + 1,
            recurringAuthorizationId,
            providerIdempotencyKey,
            createdAtUtc);
        attempt.AssociatePayment(paymentTransactionId);
        _attempts.Add(attempt);
        Status = SubscriptionRenewalStatus.Charging;
        NextRetryAtUtc = null;
        return attempt;
    }

    public DateTimeOffset? ResolveCollectionDeadline(TimeSpan? legacyGracePeriod = null) =>
        CollectionDeadlineUtc ?? (legacyGracePeriod.HasValue ? TargetPeriodStartUtc.Add(legacyGracePeriod.Value) : null);

    public bool HasCollectionEnded(DateTimeOffset nowUtc, TimeSpan? legacyGracePeriod = null) =>
        ResolveCollectionDeadline(legacyGracePeriod) is { } deadline && nowUtc >= deadline;

    public void MarkAwaitingReconciliation() => Status = SubscriptionRenewalStatus.AwaitingReconciliation;

    public void MarkRetryScheduled(DateTimeOffset retryAtUtc)
    {
        Status = SubscriptionRenewalStatus.RetryScheduled;
        NextRetryAtUtc = retryAtUtc;
    }

    public void MarkExhausted(DateTimeOffset completedAtUtc)
    {
        Status = SubscriptionRenewalStatus.Exhausted;
        CompletedAtUtc = completedAtUtc;
        NextRetryAtUtc = null;
    }

    public bool HasUnresolvedAttempt => _attempts.Any(attempt => attempt.Status is
        SubscriptionRenewalAttemptStatus.Pending or
        SubscriptionRenewalAttemptStatus.Submitted or
        SubscriptionRenewalAttemptStatus.Unknown);

    public SubscriptionRenewalAttempt? SucceededAttempt =>
        _attempts.SingleOrDefault(attempt => attempt.Status == SubscriptionRenewalAttemptStatus.Succeeded);

    /// <summary>
    /// Collection has conclusively ended without payment: the renewal was exhausted or cancelled, no attempt
    /// succeeded and no attempt has an unresolved provider outcome.
    /// </summary>
    public bool IsObligationExtinguished =>
        Status is (SubscriptionRenewalStatus.Exhausted or SubscriptionRenewalStatus.Cancelled) &&
        SucceededAttempt is null &&
        !HasUnresolvedAttempt;

    public void MarkFulfilled(DateTimeOffset completedAtUtc)
    {
        Status = SubscriptionRenewalStatus.Fulfilled;
        CompletedAtUtc = completedAtUtc;
        NextRetryAtUtc = null;
    }

    public bool MarkReminderSent(int sequence)
    {
        if (sequence <= ReminderSequenceSent || Status is SubscriptionRenewalStatus.Fulfilled or SubscriptionRenewalStatus.Cancelled)
        {
            return false;
        }

        ReminderSequenceSent = sequence;
        return true;
    }

    /// <summary>
    /// A renewal charge succeeded but the subscription can no longer be extended (for example it was
    /// cancelled immediately while the charge was in flight). The collected payment remains recorded and the
    /// renewal is flagged for financial reconciliation instead of silently extending entitlement.
    /// </summary>
    public void MarkFulfillmentBlocked(DateTimeOffset completedAtUtc)
    {
        Status = SubscriptionRenewalStatus.FulfillmentBlocked;
        CompletedAtUtc = completedAtUtc;
        NextRetryAtUtc = null;
    }

    public bool IsOpenForCancellation =>
        Status is SubscriptionRenewalStatus.Pending or
            SubscriptionRenewalStatus.AwaitingAuthorization or
            SubscriptionRenewalStatus.RetryScheduled;

    public void MarkCancelled(DateTimeOffset completedAtUtc)
    {
        Status = SubscriptionRenewalStatus.Cancelled;
        CompletedAtUtc = completedAtUtc;
        NextRetryAtUtc = null;
    }
}
