using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Microsoft.Extensions.Options;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.Subscriptions;

public sealed class RenewSubscriptionHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IRepository<SubscriptionAggregate> subscriptionRepository,
    IRepository<SubscriptionRenewal> renewalRepository,
    IRepository<RecurringPaymentAuthorization> authorizationRepository,
    IRepository<PaymentTransaction> paymentTransactionRepository,
    IRepository<SubscriptionPlan> planRepository,
    SubscriptionRenewalCharger renewalCharger,
    ICommandSender commandSender,
    IOptions<SubscriptionRenewalOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IRepository<MessageInbox> messageInboxRepository,
    ILogger<RenewSubscriptionHandler> logger) : BaseMessageHandler<RenewSubscriptionCommand>(
        customTelemetryContext,
        currentActorAccessor,
        messageContext,
        messageInboxRepository,
        unitOfWork,
        timeProvider,
        logger)
{
    protected override async Task HandleAsyncInternal(RenewSubscriptionCommand message, CancellationToken cancellationToken)
    {
        var subscription = await subscriptionRepository.FirstOrDefaultAsync(
            new SubscriptionForFulfillmentSpecification(message.SubscriptionId),
            cancellationToken);
        if (subscription is null ||
            subscription.TenantId != message.TenantId ||
            !subscription.AutoRenew ||
            subscription.CancelAtPeriodEnd ||
            subscription.CurrentPeriodEndUtc != message.TargetPeriodStartUtc)
        {
            return;
        }

        var now = Clock.GetUtcNow();
        var renewal = await renewalRepository.FirstOrDefaultAsync(
            new SubscriptionRenewalByIdentitySpecification(subscription.Id, message.TargetPeriodStartUtc),
            cancellationToken);
        var collectionDeadline = renewal?.ResolveCollectionDeadline(options.Value.GracePeriod)
            ?? message.TargetPeriodStartUtc.Add(options.Value.GracePeriod);
        var collectionEnded = now >= collectionDeadline;

        if (renewal?.Status is (
                SubscriptionRenewalStatus.Fulfilled or
                SubscriptionRenewalStatus.FulfillmentBlocked or
                SubscriptionRenewalStatus.Cancelled or
                SubscriptionRenewalStatus.Exhausted) && !collectionEnded)
        {
            return;
        }

        if (!collectionEnded && subscription.NextBillingAtUtc.HasValue && now < subscription.NextBillingAtUtc.Value)
        {
            await commandSender.ScheduleSendAsync(
                new RenewSubscriptionCommand(subscription.Id, message.TargetPeriodStartUtc),
                subscription.NextBillingAtUtc.Value,
                cancellationToken);
            return;
        }

        var currentPeriod = subscription.Periods.SingleOrDefault(period => period.PeriodEndUtc == message.TargetPeriodStartUtc);
        if (currentPeriod is null)
        {
            if (collectionEnded)
            {
                await commandSender.SendAsync(
                    new ExpireSubscriptionCommand(subscription.Id, message.TargetPeriodStartUtc)
                    {
                        TenantId = subscription.TenantId,
                        StakeholderId = renewal?.PayerStakeholderId ?? message.StakeholderId,
                        FlowId = message.FlowId
                    },
                    cancellationToken);
            }
            return;
        }

        if (renewal is null)
        {
            var periodPayment = currentPeriod.PaymentTransactionId is { } paymentId
                ? await paymentTransactionRepository.GetByIdAsync(paymentId, cancellationToken)
                : null;
            if (periodPayment is null || periodPayment.TenantId != subscription.TenantId ||
                periodPayment.CurrencyId != currentPeriod.CurrencyId || periodPayment.PaymentIntent != PaymentIntent.Subscription ||
                periodPayment.PaymentStatus != PaymentStatus.Succeeded)
            {
                throw new InvalidOperationException($"Subscription '{subscription.Id}' has no verified payment for its current period.");
            }

            var planAtRenewal = currentPeriod.PlanName is null
                ? await planRepository.GetByIdAsync(currentPeriod.PlanId, cancellationToken)
                : null;
            renewal = SubscriptionRenewal.Create(
                subscription,
                currentPeriod,
                periodPayment.StakeholderId,
                now,
                options.Value.GracePeriod,
                planAtRenewal);
            await renewalRepository.AddAsync(renewal, cancellationToken);
            await commandSender.SendAsync(
                new IssueSubscriptionRenewalInvoiceCommand(renewal.Id)
                {
                    TenantId = renewal.TenantId,
                    StakeholderId = message.StakeholderId,
                    FlowId = message.FlowId
                },
                cancellationToken);
            collectionDeadline = renewal.ResolveCollectionDeadline(options.Value.GracePeriod)
                ?? collectionDeadline;
            collectionEnded = now >= collectionDeadline;
        }

        var unresolvedAttempt = renewal.Attempts.SingleOrDefault(attempt => attempt.Status is
            SubscriptionRenewalAttemptStatus.Pending or
            SubscriptionRenewalAttemptStatus.Submitted or
            SubscriptionRenewalAttemptStatus.Unknown);
        if (unresolvedAttempt is not null)
        {
            await commandSender.ScheduleSendAsync(
                new ReconcileSubscriptionRenewalCommand(renewal.Id, unresolvedAttempt.Id)
                {
                    TenantId = renewal.TenantId,
                    StakeholderId = renewal.PayerStakeholderId
                },
                now.Add(options.Value.ReconciliationDelay),
                cancellationToken);
        }

        if (collectionEnded)
        {
            await commandSender.SendAsync(
                new ExpireSubscriptionCommand(subscription.Id, message.TargetPeriodStartUtc)
                {
                    TenantId = renewal.TenantId,
                    StakeholderId = renewal.PayerStakeholderId,
                    FlowId = message.FlowId
                },
                cancellationToken);

            if (unresolvedAttempt is null && renewal.SucceededAttempt is null &&
                renewal.Status is not (
                    SubscriptionRenewalStatus.Fulfilled or
                    SubscriptionRenewalStatus.FulfillmentBlocked or
                    SubscriptionRenewalStatus.Cancelled or
                    SubscriptionRenewalStatus.Exhausted))
            {
                renewal.MarkExhausted(now);
                await commandSender.SendAsync(
                    new VoidSubscriptionRenewalInvoiceCommand(renewal.Id, "The renewal collection deadline elapsed before another payment attempt could begin.")
                    {
                        TenantId = renewal.TenantId,
                        StakeholderId = renewal.PayerStakeholderId,
                        FlowId = message.FlowId
                    },
                    cancellationToken);
            }
            return;
        }

        if (unresolvedAttempt is not null || renewal.Status is SubscriptionRenewalStatus.Fulfilled or
            SubscriptionRenewalStatus.FulfillmentBlocked or
            SubscriptionRenewalStatus.Cancelled or
            SubscriptionRenewalStatus.Exhausted)
        {
            return;
        }

        var authorizations = await authorizationRepository.ListAsync(
            new UsableRecurringPaymentAuthorizationSpecification(
                subscription.TenantId,
                subscription.BillingAccountId,
                renewal.CurrencyId,
                now,
                includeAll: true),
            cancellationToken);

        for (var index = 0; index < options.Value.ReminderSchedule.Length; index++)
        {
            var reminderAt = message.TargetPeriodStartUtc.Add(options.Value.ReminderSchedule[index]);
            if (reminderAt <= now || reminderAt >= collectionDeadline)
            {
                continue;
            }
            await commandSender.ScheduleSendAsync(
                new SendSubscriptionRenewalReminderCommand(subscription.Id, renewal.Id, index + 1),
                reminderAt,
                cancellationToken);
        }
        await commandSender.ScheduleSendAsync(
            new ExpireSubscriptionCommand(subscription.Id, message.TargetPeriodStartUtc),
            collectionDeadline,
            cancellationToken);

        foreach (var authorization in authorizations)
        {
            if (await renewalCharger.IsAuthorizationForPayerAsync(renewal, authorization, cancellationToken))
            {
                await renewalCharger.ChargeAsync(renewal, subscription, authorization, cancellationToken);
                return;
            }
        }

        renewal.MarkAwaitingAuthorization();

        CustomTelemetryContext.AddCustomEvent(
            Observability.EventNames.Subscriptions.RenewalAwaitingAuthorization,
            ObservabilityEventProperties.Create(
                ActorAccessor,
                message.StakeholderId,
                additionalProperties: new Dictionary<string, string>
                {
                    [Observability.PropertyNames.Subscriptions.SubscriptionId] = subscription.Id.ToString(),
                    [Observability.PropertyNames.Subscriptions.RenewalId] = renewal.Id.ToString(),
                    [Observability.PropertyNames.Subscriptions.BillingAccountId] = subscription.BillingAccountId.ToString()
                }));

        logger.LogWarning(
            "Subscription renewal {RenewalId} is awaiting a usable recurring payment authorization.",
            renewal.Id);
    }
}
