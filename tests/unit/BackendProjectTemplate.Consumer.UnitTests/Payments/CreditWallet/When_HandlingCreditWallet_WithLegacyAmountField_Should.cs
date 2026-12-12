using BackendProjectTemplate.Contracts.Commands.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using Shouldly;
using System.Text.Json;

namespace BackendProjectTemplate.Consumer.UnitTests.Payments.CreditWallet;

/// <summary>
/// Messages queued before the monetary refactor carried "amount" in minor units (NGN 1,500.50 as 150050). The field
/// is no longer part of the contract, so such a message is still consumable but its amount is ignored: the credit is
/// always taken from the persisted payment, which the database migration already expressed in currency units.
/// </summary>
public sealed class When_HandlingCreditWallet_WithLegacyAmountField_Should
{
    [Fact]
    public async Task IgnoreTheLegacyAmountAndCreditThePersistedPaymentAmount()
    {
        var context = new PaymentsConsumerTestContext();
        context.SetCorrelationId();
        var currencyId = Guid.CreateVersion7();
        var arranged = context.CreateCreditWalletCommand(1500.50m, currencyId);
        var legacyJson = $$"""
            {
              "paymentTransactionId": "{{arranged.PaymentTransactionId}}",
              "merchantReference": "{{arranged.MerchantReference}}",
              "amount": 150050,
              "currencyId": "{{currencyId}}",
              "stakeholderId": "{{arranged.StakeholderId}}",
              "tenantId": "{{arranged.TenantId}}",
              "flowId": "{{arranged.FlowId}}"
            }
            """;
        var command = JsonSerializer.Deserialize<CreditWalletCommand>(legacyJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var existingWallet = Wallet.Create(arranged.StakeholderId!.Value, arranged.TenantId, currencyId);

        context.WalletTransactionRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<WalletTransaction>>(), Arg.Any<CancellationToken>())
            .Returns((WalletTransaction?)null);
        context.CurrencyRepository.GetByIdAsync(currencyId, Arg.Any<CancellationToken>())
            .Returns(context.CreateCurrency(currencyId, "NGN"));
        context.WalletRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Wallet>>(), Arg.Any<CancellationToken>())
            .Returns(existingWallet);

        await context.CreateCreditWalletHandler().HandleAsync(command.ShouldNotBeNull(), CancellationToken.None);

        existingWallet.Balance.ShouldBe(1500.50m);
    }
}
