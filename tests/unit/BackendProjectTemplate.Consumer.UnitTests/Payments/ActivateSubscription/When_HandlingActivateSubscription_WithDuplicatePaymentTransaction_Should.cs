using BackendProjectTemplate.Contracts.Commands.Subscriptions;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Consumer.UnitTests.Payments.ActivateSubscription;

public sealed class When_HandlingActivateSubscription_WithDuplicatePaymentTransaction_Should
{
    [Fact]
    public async Task IgnoreMessage()
    {
        var context = new PaymentsConsumerTestContext();
        context.SetCorrelationId();
        var command = context.CreateActivateSubscriptionCommand(5000m, Guid.CreateVersion7());

        context.SubscriptionActivationRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionActivation>>(), Arg.Any<CancellationToken>())
            .Returns(SubscriptionActivation.Create(
                command.PaymentTransactionId,
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                command.StakeholderId!.Value,
                command.TenantId,
                null,
                5000m,
                command.CurrencyId,
                context.Clock.GetUtcNow()));

        await context.CreateActivateSubscriptionHandler().HandleAsync(command, CancellationToken.None);

        context.CustomTelemetryContext.Received(1).AddCustomEvent("payment.fulfillment.result",
            Arg.Is<Dictionary<string, string>>(fields =>
                fields["payment_intent"] == "Subscription" && fields["outcome"] == "Duplicate"));

        await context.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        // A redelivered activation schedules no second renewal or upcoming-renewal notice.
        await context.CommandSender.DidNotReceiveWithAnyArgs()
            .ScheduleSendAsync<SendUpcomingRenewalNoticeCommand>(default!, default, default);
        await context.CommandSender.DidNotReceiveWithAnyArgs()
            .ScheduleSendAsync<RenewSubscriptionCommand>(default!, default, default);
    }
}
