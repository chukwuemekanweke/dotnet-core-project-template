using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Consumer.UnitTests.Payments.CreditWallet;

public sealed class When_HandlingCreditWallet_WithDuplicatePaymentTransaction_Should
{
    [Fact]
    public async Task IgnoreMessage()
    {
        var context = new PaymentsConsumerTestContext();
        context.SetCorrelationId();
        var command = context.CreateCreditWalletCommand(2500m, Guid.CreateVersion7());

        context.WalletTransactionRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<WalletTransaction>>(), Arg.Any<CancellationToken>())
            .Returns(WalletTransaction.CreateCredit(Guid.CreateVersion7(), command.PaymentTransactionId, command.MerchantReference, 2500m, command.CurrencyId, WalletTransactionCategory.WalletFunding, WalletTransactionNarratives.WalletFunding.Title, WalletTransactionNarratives.WalletFunding.CreateDescription()));

        await context.CreateCreditWalletHandler().HandleAsync(command, CancellationToken.None);

        context.CustomTelemetryContext.Received(1).AddCustomEvent("payment.fulfillment.result",
            Arg.Is<Dictionary<string, string>>(fields =>
                fields["payment_intent"] == "WalletTopUp" && fields["outcome"] == "Duplicate"));

        await context.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await context.WalletRepository.DidNotReceive().AddAsync(Arg.Any<Wallet>(), Arg.Any<CancellationToken>());
        context.WalletRepository.DidNotReceive().Update(Arg.Any<Wallet>());
    }
}

