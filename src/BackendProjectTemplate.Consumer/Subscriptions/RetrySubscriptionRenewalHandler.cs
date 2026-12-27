using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Microsoft.Extensions.Options;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.Subscriptions;

public sealed class RetrySubscriptionRenewalHandler(
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IRepository<SubscriptionRenewal> renewalRepository,
    IRepository<SubscriptionAggregate> subscriptionRepository,
    IRepository<RecurringPaymentAuthorization> authorizationRepository,
    ICommandSender commandSender,
    SubscriptionRenewalCharger renewalCharger,
    IOptions<SubscriptionRenewalOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IRepository<MessageInbox> messageInboxRepository,
    ILogger<RetrySubscriptionRenewalHandler> logger) : BaseMessageHandler<RetrySubscriptionRenewalCommand>(
        customTelemetryContext,
        currentActorAccessor,
        messageContext,
        messageInboxRepository,
        unitOfWork,
        timeProvider,
        logger)
{
    protected override async Task HandleAsyncInternal(RetrySubscriptionRenewalCommand message, CancellationToken cancellationToken)
    {
        var renewal = await renewalRepository.FirstOrDefaultAsync(
            new SubscriptionRenewalByIdSpecification(message.RenewalId),
            cancellationToken);
        var now = Clock.GetUtcNow();
        if (renewal is null ||
            renewal.TenantId != message.TenantId ||
            renewal.Status != SubscriptionRenewalStatus.RetryScheduled ||
            renewal.Attempts.Count != message.ExpectedAttemptNumber)
        {
            return;
        }

        if (renewal.HasCollectionEnded(now, options.Value.GracePeriod))
        {
            if (!renewal.HasUnresolvedAttempt && renewal.SucceededAttempt is null)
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
            await commandSender.SendAsync(
                new ExpireSubscriptionCommand(renewal.SubscriptionId, renewal.TargetPeriodStartUtc)
                {
                    TenantId = renewal.TenantId,
                    StakeholderId = renewal.PayerStakeholderId,
                    FlowId = message.FlowId
                },
                cancellationToken);
            return;
        }

        if (renewal.NextRetryAtUtc.HasValue && now < renewal.NextRetryAtUtc.Value)
        {
            return;
        }

        var previousAttempt = renewal.Attempts.OrderByDescending(attempt => attempt.AttemptNumber).First();
        var authorization = await authorizationRepository.GetByIdAsync(previousAttempt.RecurringAuthorizationId, cancellationToken);
        if (authorization is null || !authorization.IsUsableAt(now) || authorization.CurrencyId != renewal.CurrencyId)
        {
            renewal.MarkAwaitingAuthorization();
            return;
        }

        var subscription = await subscriptionRepository.FirstOrDefaultAsync(
            new SubscriptionForFulfillmentSpecification(renewal.SubscriptionId),
            cancellationToken);
        if (subscription is null || !subscription.AutoRenew || subscription.CancelAtPeriodEnd ||
            subscription.CurrentPeriodEndUtc != renewal.TargetPeriodStartUtc)
        {
            renewal.MarkCancelled(now);
            await commandSender.SendAsync(
                new VoidSubscriptionRenewalInvoiceCommand(renewal.Id, "The renewal obligation was cancelled before another attempt.")
                {
                    TenantId = renewal.TenantId,
                    StakeholderId = message.StakeholderId,
                    FlowId = message.FlowId
                },
                cancellationToken);
            return;
        }

        if (!await renewalCharger.IsAuthorizationForPayerAsync(renewal, authorization, cancellationToken))
        {
            renewal.MarkAwaitingAuthorization();
            return;
        }

        await renewalCharger.ChargeAsync(renewal, subscription, authorization, cancellationToken);
    }
}
