using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.IssueReceipt;

public sealed class When_IssuingReceipt_ForAnotherStakeholder_Should
{
    [Fact]
    public async Task RejectSameTenantCrossStakeholderAttribution()
    {
        var tenantId = Guid.CreateVersion7();
        var account = BillingAccount.Create(
            tenantId,
            BillingAccountOwnerType.Stakeholder,
            Guid.CreateVersion7(),
            "Customer A");
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"), PaymentIntent.WalletTopUp, Guid.CreateVersion7(), 5000,
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), tenantId);
        var accountRepository = Substitute.For<IRepository<BillingAccount>>();
        accountRepository.GetByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);
        var paymentRepository = Substitute.For<IRepository<PaymentTransaction>>();
        paymentRepository.GetByIdAsync(payment.Id, Arg.Any<CancellationToken>()).Returns(payment);
        var unitOfWork = Substitute.For<IUnitOfWork>();
        var handler = new IssueReceiptHandler(
            Substitute.For<IRepository<Receipt>>(),
            Substitute.For<IRepository<Invoice>>(),
            accountRepository,
            paymentRepository,
            Substitute.For<IRepository<Currency>>(),
            Substitute.For<IRepository<SubscriptionPurchase>>(),
            Substitute.For<IFinancialDocumentNumberAllocator>(),
            unitOfWork,
            TimeProvider.System,
            Substitute.For<ILogger<IssueReceiptHandler>>());
        var command = new IssueReceiptCommand(
            tenantId,
            account.Id,
            payment.Id,
            DocumentPartySnapshot.Create("Issuer", "NG"),
            DocumentPartySnapshot.Create("Recipient", "NG"),
            "Wallet funding",
            "wallet_funding");

        var result = await handler.HandleAsync(command, CancellationToken.None);

        result.ShouldBeNull();
        await unitOfWork.DidNotReceive().BeginTransactionAsync(Arg.Any<CancellationToken>());
    }
}
