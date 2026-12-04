using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Application.Payments.Common;

public static class UnsuccessfulPaymentNotification
{
    // Subscription payments release their Pending subscription on any unsuccessful outcome; any payment that
    // explicitly Failed also emails the payer. Renewal charges never reach here (they use the renewal reminder).
    public static Task PublishAsync(
        PaymentTransaction transaction,
        IEventPublisher eventPublisher,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!transaction.HasReachedTerminalState() ||
            transaction.PaymentStatus == PaymentStatus.Succeeded ||
            (transaction.PaymentIntent != PaymentIntent.Subscription && transaction.PaymentStatus != PaymentStatus.Failed))
        {
            return Task.CompletedTask;
        }

        return eventPublisher.PublishAsync(
            new UnsuccessfulPaymentConcluded
            {
                PaymentTransactionId = transaction.Id,
                MerchantReference = transaction.MerchantReference,
                PaymentIntent = transaction.PaymentIntent,
                PaymentStatus = transaction.PaymentStatus,
                StakeholderId = transaction.StakeholderId,
                TenantId = transaction.TenantId,
                FlowId = string.Empty,
                OccuredAt = now
            },
            cancellationToken);
    }
}
