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

public sealed class When_IssuingReceipt_WithVerifiedPayment_Should
{
    [Fact]
    public async Task UsePersistedPaymentTruthAndCommitReceipt()
    {
        var tenantId = Guid.CreateVersion7();
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var stakeholderId = Guid.CreateVersion7();
        var billingAccount = BillingAccount.Create(tenantId, BillingAccountOwnerType.Stakeholder, stakeholderId, "Customer");
        var currency = Currency.Create("NGN", "Naira", true);
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"), PaymentIntent.WalletTopUp, Guid.CreateVersion7(), 5000,
            currency.Id, Guid.CreateVersion7(), Guid.CreateVersion7(), stakeholderId, tenantId);
        payment.MarkInitiated("provider-reference", null, now.AddHours(1), null);
        payment.MarkSucceeded(payment.ProviderReference, "verified", now);
        var receiptRepository = Substitute.For<IRepository<Receipt>>();
        receiptRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Receipt>>(), Arg.Any<CancellationToken>()).Returns((Receipt?)null);
        var invoiceRepository = Substitute.For<IRepository<Invoice>>();
        var billingAccountRepository = Substitute.For<IRepository<BillingAccount>>();
        billingAccountRepository.GetByIdAsync(billingAccount.Id, Arg.Any<CancellationToken>()).Returns(billingAccount);
        var paymentRepository = Substitute.For<IRepository<PaymentTransaction>>();
        paymentRepository.GetByIdAsync(payment.Id, Arg.Any<CancellationToken>()).Returns(payment);
        var currencyRepository = Substitute.For<IRepository<Currency>>();
        currencyRepository.GetByIdAsync(currency.Id, Arg.Any<CancellationToken>()).Returns(currency);
        var purchaseRepository = Substitute.For<IRepository<SubscriptionPurchase>>();
        var allocator = Substitute.For<IFinancialDocumentNumberAllocator>();
        allocator.AllocateAsync(tenantId, FinancialDocumentType.Receipt, "2026", Arg.Any<CancellationToken>()).Returns(3L);
        var transaction = Substitute.For<IUnitOfWorkTransaction>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(transaction);
        var handler = new IssueReceiptHandler(
            receiptRepository, invoiceRepository, billingAccountRepository, paymentRepository, currencyRepository,
            purchaseRepository, allocator, unitOfWork, new FixedTimeProvider(now), Substitute.For<ILogger<IssueReceiptHandler>>());
        var command = new IssueReceiptCommand(
            tenantId, billingAccount.Id, payment.Id,
            DocumentPartySnapshot.Create("Issuer", "NG"), DocumentPartySnapshot.Create("Recipient", "NG"),
            "Wallet funding", "wallet_funding");

        var result = await handler.HandleAsync(command, CancellationToken.None);

        result.ShouldNotBeNull().PublicNumber.ShouldBe("RCT-2026-000003");
        result.AlreadyExisted.ShouldBeFalse();
        await receiptRepository.Received(1).AddAsync(
            Arg.Is<Receipt>(receipt => receipt.AmountReceived == 50.00m && receipt.PaymentTransactionId == payment.Id),
            Arg.Any<CancellationToken>());
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    private sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => value;
    }
}
