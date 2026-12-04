using BackendProjectTemplate.Application.Payments.Common;
using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Application.UnitTests.Payments;

public sealed class When_PublishingUnsuccessfulPaymentNotification_Should
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(PaymentIntent.WalletTopUp, true, 1)]
    [InlineData(PaymentIntent.WalletTopUp, false, 0)]
    [InlineData(PaymentIntent.Subscription, true, 1)]
    [InlineData(PaymentIntent.Subscription, false, 1)]
    public async Task PublishWalletTopUpsOnlyWhenTheyFailed(PaymentIntent intent, bool failed, int expected)
    {
        var publisher = Substitute.For<IEventPublisher>();
        var payment = PaymentTransaction.Create(
            "merchant-ref", intent, Guid.CreateVersion7(), 1000m, Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        payment.MarkInitiated("provider-ref", null, null, "initiated");
        if (failed)
        {
            payment.MarkFailed("provider-ref", "declined", "failed", Now);
        }
        else
        {
            payment.MarkExpired("provider-ref", "checkout_expired", "expired");
        }

        await UnsuccessfulPaymentNotification.PublishAsync(payment, publisher, Now, CancellationToken.None);

        await publisher.Received(expected).PublishAsync(
            Arg.Is<UnsuccessfulPaymentConcluded>(message => message.PaymentTransactionId == payment.Id),
            Arg.Any<CancellationToken>());
    }
}
