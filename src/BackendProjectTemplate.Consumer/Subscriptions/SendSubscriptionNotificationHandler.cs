using BackendProjectTemplate.Consumer.Notifications;
using BackendProjectTemplate.Consumer.Notifications.Payloads;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.Subscriptions;

/// <summary>
/// Emails the billing-account owner about a committed subscription lifecycle change. Each kind is sent at most
/// once per subscription: the notification ID is derived from the subscription and kind. The handler re-reads
/// the subscription and stays silent if the state no longer matches the notice (for example a scheduled
/// cancellation that was overtaken by an immediate one).
/// </summary>
public sealed class SendSubscriptionNotificationHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IRepository<SubscriptionAggregate> subscriptionRepository,
    IRepository<SubscriptionAllocation> allocationRepository,
    SubscriptionNotificationRecipients recipients,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IRepository<MessageInbox> messageInboxRepository,
    ILogger<SendSubscriptionNotificationHandler> logger) : BaseMessageHandler<SendSubscriptionNotificationCommand>(
        customTelemetryContext,
        currentActorAccessor,
        messageContext,
        messageInboxRepository,
        unitOfWork,
        timeProvider,
        logger)
{
    protected override async Task HandleAsyncInternal(
        SendSubscriptionNotificationCommand message,
        CancellationToken cancellationToken)
    {
        var subscription = await subscriptionRepository.FirstOrDefaultAsync(
            new SubscriptionForFulfillmentSpecification(message.SubscriptionId),
            cancellationToken);
        if (subscription is null || subscription.TenantId != message.TenantId)
        {
            logger.LogWarning(
                "Skipped {Kind} notification because subscription {SubscriptionId} was not found in the command tenant.",
                message.Kind,
                message.SubscriptionId);
            return;
        }

        var recipient = await recipients.ResolveAsync(subscription, cancellationToken);
        var planName = await recipients.GetPlanNameAsync(subscription.PlanId, cancellationToken);
        if (recipient is null || planName is null)
        {
            logger.LogInformation(
                "Skipped {Kind} notification for subscription {SubscriptionId}: no stakeholder recipient or plan name.",
                message.Kind,
                subscription.Id);
            return;
        }

        var notification = message.Kind switch
        {
            SubscriptionNotificationKinds.Activated => CreateActivated(subscription, recipient, planName),
            SubscriptionNotificationKinds.Allocated => await CreateAllocatedAsync(subscription, recipient, planName, cancellationToken),
            SubscriptionNotificationKinds.CancellationScheduled => CreateCancellationScheduled(subscription, recipient, planName),
            SubscriptionNotificationKinds.Cancelled => CreateCancelled(subscription, recipient, planName),
            SubscriptionNotificationKinds.TrialExpired => await CreateTrialExpiredAsync(subscription, recipient, cancellationToken),
            _ => throw new CannotProcessMessageNonTransientException(
                $"Unknown subscription notification kind '{message.Kind}'.")
        };
        if (notification is null)
        {
            logger.LogInformation(
                "Skipped {Kind} notification because subscription {SubscriptionId} is now {Status}.",
                message.Kind,
                subscription.Id,
                subscription.Status);
            return;
        }

        var (notificationType, payload) = notification.Value;
        await commandSender.SendAsync(
            NotificationCommandFactory.CreateEmail(recipient, notificationType, payload, subscription.Id, message.Kind),
            cancellationToken);
    }

    private static (NotificationType, IEmailNotificationPayload)? CreateActivated(
        SubscriptionAggregate subscription,
        StakeholderReadModel recipient,
        string planName)
    {
        var firstPaidPeriod = subscription.Periods
            .Where(period => period.ActivationSource == SubscriptionActivationSource.PaidPurchase)
            .OrderBy(period => period.PeriodStartUtc)
            .FirstOrDefault();
        if (subscription.Status != SubscriptionStatus.Active || firstPaidPeriod is null)
        {
            return null;
        }

        return (NotificationType.SubscriptionActivated, new SubscriptionActivatedPayload(
            recipient.FirstName,
            planName,
            firstPaidPeriod.BillingInterval,
            firstPaidPeriod.PeriodStartUtc,
            firstPaidPeriod.PeriodEndUtc,
            subscription.AutoRenew));
    }

    private async Task<(NotificationType, IEmailNotificationPayload)?> CreateAllocatedAsync(
        SubscriptionAggregate subscription,
        StakeholderReadModel recipient,
        string planName,
        CancellationToken cancellationToken)
    {
        if (subscription.Status != SubscriptionStatus.Active)
        {
            return null;
        }

        var allocation = await allocationRepository.FirstOrDefaultAsync(
            new SubscriptionAllocationBySubscriptionIdSpecification(subscription.Id),
            cancellationToken);
        if (allocation is null)
        {
            return null;
        }

        return (NotificationType.SubscriptionAllocated, new SubscriptionAllocatedPayload(
            recipient.FirstName,
            planName,
            allocation.StartAtUtc,
            allocation.EndAtUtc,
            allocation.AllocationSource == SubscriptionAllocationSource.Trial));
    }

    private static (NotificationType, IEmailNotificationPayload)? CreateCancellationScheduled(
        SubscriptionAggregate subscription,
        StakeholderReadModel recipient,
        string planName) =>
        subscription is { Status: SubscriptionStatus.Active, CancelAtPeriodEnd: true, CurrentPeriodEndUtc: { } accessEndsAtUtc }
            ? (NotificationType.SubscriptionCancelled, new SubscriptionCancelledPayload(recipient.FirstName, planName, accessEndsAtUtc))
            : null;

    private static (NotificationType, IEmailNotificationPayload)? CreateCancelled(
        SubscriptionAggregate subscription,
        StakeholderReadModel recipient,
        string planName) =>
        subscription.Status == SubscriptionStatus.Cancelled
            ? (NotificationType.SubscriptionCancelled, new SubscriptionCancelledPayload(recipient.FirstName, planName, null))
            : null;

    private async Task<(NotificationType, IEmailNotificationPayload)?> CreateTrialExpiredAsync(
        SubscriptionAggregate subscription,
        StakeholderReadModel recipient,
        CancellationToken cancellationToken)
    {
        if (subscription.Status is not (SubscriptionStatus.Expired or SubscriptionStatus.Cancelled))
        {
            return null;
        }

        var allocation = await allocationRepository.FirstOrDefaultAsync(
            new SubscriptionAllocationBySubscriptionIdSpecification(subscription.Id),
            cancellationToken);
        return allocation?.AllocationSource == SubscriptionAllocationSource.Trial
            ? (NotificationType.TrialExpired, new TrialExpiredPayload(recipient.FirstName))
            : null;
    }
}
