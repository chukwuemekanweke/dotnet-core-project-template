using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Microsoft.Extensions.Options;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.Subscriptions;

public sealed class ExpireSubscriptionHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IRepository<SubscriptionAggregate> subscriptionRepository,
    ISubscriptionLifecyclePersistence lifecyclePersistence,
    IRepository<SubscriptionAllocation> allocationRepository,
    IRepository<SubscriptionRenewal> renewalRepository,
    ICommandSender commandSender,
    IOptions<SubscriptionRenewalOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IRepository<MessageInbox> messageInboxRepository,
    ILogger<ExpireSubscriptionHandler> logger) : BaseMessageHandler<ExpireSubscriptionCommand>(
        customTelemetryContext,
        currentActorAccessor,
        messageContext,
        messageInboxRepository,
        unitOfWork,
        timeProvider,
        logger)
{
    protected override async Task HandleAsyncInternal(ExpireSubscriptionCommand message, CancellationToken cancellationToken)
    {
        var subscription = await subscriptionRepository.FirstOrDefaultAsync(
            new SubscriptionForFulfillmentSpecification(message.SubscriptionId),
            cancellationToken);
        var now = Clock.GetUtcNow();
        if (subscription is null ||
            subscription.TenantId != message.TenantId ||
            subscription.Status != SubscriptionStatus.Active ||
            subscription.CurrentPeriodEndUtc != message.ExpectedPeriodEndUtc ||
            now < message.ExpectedPeriodEndUtc)
        {
            return;
        }

        // Expiry ends collection: an open renewal with no unresolved attempt is conclusively exhausted, which
        // extinguishes the obligation and voids its unpaid invoice. An attempt with an ambiguous provider outcome is
        // left to its reconciliation, which exhausts the renewal (and requests the void) if it resolves as failed.
        var renewal = await renewalRepository.FirstOrDefaultAsync(
            new SubscriptionRenewalByIdentitySpecification(subscription.Id, message.ExpectedPeriodEndUtc),
            cancellationToken);
        if (renewal is not null)
        {
            var collectionDeadline = renewal.ResolveCollectionDeadline(options.Value.GracePeriod);
            if (collectionDeadline.HasValue && now < collectionDeadline.Value)
            {
                await commandSender.ScheduleSendAsync(
                    new ExpireSubscriptionCommand(subscription.Id, message.ExpectedPeriodEndUtc)
                    {
                        TenantId = renewal.TenantId,
                        StakeholderId = message.StakeholderId,
                        FlowId = message.FlowId
                    },
                    collectionDeadline.Value,
                    cancellationToken);
                return;
            }

            if (renewal.SucceededAttempt is not null &&
                renewal.Status is not (SubscriptionRenewalStatus.Fulfilled or SubscriptionRenewalStatus.FulfillmentBlocked))
            {
                logger.LogWarning(
                    "Subscription {SubscriptionId} reached its collection deadline after renewal {RenewalId} succeeded but before fulfillment completed; expiry is deferred to the payment fulfillment workflow.",
                    subscription.Id,
                    renewal.Id);
                return;
            }

            if (renewal.HasUnresolvedAttempt)
            {
                logger.LogWarning(
                    "Subscription {SubscriptionId} expired while renewal {RenewalId} has an unresolved payment attempt; its invoice is not voided yet.",
                    subscription.Id,
                    renewal.Id);
            }
            else if (renewal.Status is not (
                SubscriptionRenewalStatus.Fulfilled or
                SubscriptionRenewalStatus.FulfillmentBlocked or
                SubscriptionRenewalStatus.Exhausted or
                SubscriptionRenewalStatus.Cancelled))
            {
                renewal.MarkExhausted(now);
            }

            if (renewal.IsObligationExtinguished)
            {
                await commandSender.SendAsync(
                    new VoidSubscriptionRenewalInvoiceCommand(renewal.Id, "The renewal grace period ended without payment.")
                    {
                        TenantId = renewal.TenantId,
                        StakeholderId = message.StakeholderId,
                        FlowId = message.FlowId
                    },
                    cancellationToken);
            }
        }

        subscription.End(now, message.MessageId);
        var history = subscription.StatusHistory.Single(item => item.OperationId == message.MessageId);
        await lifecyclePersistence.AddStatusHistoryAsync(history, cancellationToken);
        if (subscription.Periods.Any(period => period.ActivationSource == SubscriptionActivationSource.AdministrativeAllocation))
        {
            var allocation = await allocationRepository.FirstOrDefaultAsync(
                new SubscriptionAllocationBySubscriptionIdSpecification(subscription.Id),
                cancellationToken);
            if (allocation?.AllocationSource == SubscriptionAllocationSource.Trial)
            {
                await commandSender.SendAsync(
                    new SendSubscriptionNotificationCommand(subscription.Id, SubscriptionNotificationKinds.TrialExpired)
                    {
                        TenantId = subscription.TenantId
                    },
                    cancellationToken);
            }
        }

        CustomTelemetryContext.AddCustomEvent(
            Observability.EventNames.Subscriptions.Expired,
            ObservabilityEventProperties.Create(
                ActorAccessor,
                message.StakeholderId,
                additionalProperties: new Dictionary<string, string>
                {
                    [Observability.PropertyNames.Subscriptions.SubscriptionId] = subscription.Id.ToString(),
                    [Observability.PropertyNames.Subscriptions.BillingAccountId] = subscription.BillingAccountId.ToString()
                }));
    }
}
