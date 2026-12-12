using BackendProjectTemplate.Domain.Payments.Entities;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Payments.CreditWallet;

public sealed class When_HandlingCreditWallet_WithUnderpaidPayment_Should
{
    [Fact]
    public async Task CreditOnlyTheAmountActuallyPaid()
    {
        var context = new PaymentsConsumerTestContext();
        context.SetCorrelationId();
        var currencyId = Guid.CreateVersion7();
        var command = context.CreateCreditWalletCommand(2500.50m, currencyId, amountPaid: 1000.25m);
        var existingWallet = Wallet.Create(command.StakeholderId!.Value, command.TenantId, currencyId);
        WalletTransaction? capturedTransaction = null;

        context.WalletTransactionRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<WalletTransaction>>(), Arg.Any<CancellationToken>())
            .Returns((WalletTransaction?)null);
        context.CurrencyRepository.GetByIdAsync(currencyId, Arg.Any<CancellationToken>())
            .Returns(context.CreateCurrency(currencyId, "NGN"));
        context.WalletRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Wallet>>(), Arg.Any<CancellationToken>())
            .Returns(existingWallet);
        context.WalletTransactionRepository.AddAsync(Arg.Do<WalletTransaction>(transaction => capturedTransaction = transaction), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        await context.CreateCreditWalletHandler().HandleAsync(command, CancellationToken.None);

        existingWallet.Balance.ShouldBe(1000.25m);
        capturedTransaction.ShouldNotBeNull().Amount.ShouldBe(1000.25m);
    }
}
