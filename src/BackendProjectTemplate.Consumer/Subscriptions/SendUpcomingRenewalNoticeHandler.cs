using BackendProjectTemplate.Consumer.Notifications;
using BackendProjectTemplate.Consumer.Notifications.Payloads;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.Subscriptions;

/// <summary>
/// Sends the pre-renewal heads-up. It re-checks that the renewal will still happen as scheduled (active,
/// auto-renewing, not cancelling, same period end, usable payment authorization) and quotes the amount the
/// renewal will charge: the ending period's price. The email must reach the provider before the renewal time.
/// </summary>
public sealed class SendUpcomingRenewalNoticeHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IRepository<SubscriptionAggregate> subscriptionRepository,
    IRepository<RecurringPaymentAuthorization> authorizationRepository,
    IRepository<Currency> currencyRepository,
    SubscriptionNotificationRecipients recipients,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IRepository<MessageInbox> messageInboxRepository,
    ILogger<SendUpcomingRenewalNoticeHandler> logger) : BaseMessageHandler<SendUpcomingRenewalNoticeCommand>(
        customTelemetryContext,
        currentActorAccessor,
        messageContext,
        messageInboxRepository,
        unitOfWork,
        timeProvider,
        logger)
{
    protected override async Task HandleAsyncInternal(
        SendUpcomingRenewalNoticeCommand message,
        CancellationToken cancellationToken)
    {
        var now = Clock.GetUtcNow();
        var subscription = await subscriptionRepository.FirstOrDefaultAsync(
            new SubscriptionForFulfillmentSpecification(message.SubscriptionId),
            cancellationToken);
        var endingPeriod = subscription?.Periods.SingleOrDefault(period => period.PeriodEndUtc == message.RenewsAtUtc);
        if (subscription is null ||
            endingPeriod is null ||
            subscription.TenantId != message.TenantId ||
            subscription.Status != SubscriptionStatus.Active ||
            !subscription.AutoRenew ||
            subscription.CancelAtPeriodEnd ||
            subscription.CurrentPeriodEndUtc != message.RenewsAtUtc ||
            now >= message.RenewsAtUtc)
        {
            return;
        }

        var authorization = await authorizationRepository.FirstOrDefaultAsync(
            new UsableRecurringPaymentAuthorizationSpecification(
                subscription.TenantId,
                subscription.BillingAccountId,
                endingPeriod.CurrencyId,
                now),
            cancellationToken);
        if (authorization is null)
        {
            // The renewal cannot be charged automatically; the renewal reminder covers that case.
            logger.LogInformation(
                "Skipped upcoming renewal notice for subscription {SubscriptionId}: no usable payment authorization.",
                subscription.Id);
            return;
        }

        var recipient = await recipients.ResolveAsync(subscription, cancellationToken);
        var planName = await recipients.GetPlanNameAsync(subscription.PlanId, cancellationToken);
        var currency = await currencyRepository.GetByIdAsync(endingPeriod.CurrencyId, cancellationToken);
        if (recipient is null || planName is null)
        {
            logger.LogInformation(
                "Skipped upcoming renewal notice for subscription {SubscriptionId}: no stakeholder recipient or plan name.",
                subscription.Id);
            return;
        }

        if (!CurrencyMinorUnits.TryFormat(endingPeriod.Price, currency?.CurrencyCode, recipient.Language, out var amount))
        {
            logger.LogWarning(
                "Skipped upcoming renewal notice for subscription {SubscriptionId}: the renewal amount cannot be displayed for its currency.",
                subscription.Id);
            return;
        }

        await commandSender.SendAsync(
            NotificationCommandFactory.CreateEmail(
                recipient,
                NotificationType.UpcomingRenewal,
                new UpcomingRenewalPayload(
                    recipient.FirstName,
                    planName,
                    endingPeriod.BillingInterval,
                    message.RenewsAtUtc,
                    amount),
                subscription.Id,
                $"upcoming-renewal:{message.RenewsAtUtc.ToUnixTimeSeconds()}",
                deliverBeforeUtc: message.RenewsAtUtc),
            cancellationToken);
    }
}
