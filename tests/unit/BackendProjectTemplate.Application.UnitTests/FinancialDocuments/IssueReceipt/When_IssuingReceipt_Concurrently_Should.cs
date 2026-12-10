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

public sealed class When_IssuingReceipt_Concurrently_Should
{
    [Fact]
    public async Task ReturnTheEquivalentCommittedWinner()
    {
        var tenantId = Guid.CreateVersion7();
        var stakeholderId = Guid.CreateVersion7();
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var account = BillingAccount.Create(tenantId, BillingAccountOwnerType.Stakeholder, stakeholderId, "Customer");
        var currency = Currency.Create("NGN", "Naira", true);
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"), PaymentIntent.WalletTopUp, Guid.CreateVersion7(), 5000,
            currency.Id, Guid.CreateVersion7(), Guid.CreateVersion7(), stakeholderId, tenantId);
        payment.MarkInitiated("provider-reference", null, now.AddHours(1), null);
        payment.MarkSucceeded(payment.ProviderReference, "verified", now);
        var issuer = DocumentPartySnapshot.Create("Issuer", "NG");
        var recipient = DocumentPartySnapshot.Create("Recipient", "NG");
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, 2);
        var winner = Receipt.IssueFromVerifiedPayment(
            tenantId, account.Id, account.OwnerType, "2026", 8, now, evidence, "NGN", 2,
            issuer, recipient, "wallet_funding", null, "Wallet funding");
        var receiptRepository = Substitute.For<IRepository<Receipt>>();
        receiptRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Receipt>>(), Arg.Any<CancellationToken>())
            .Returns((Receipt?)null, winner);
        var invoiceRepository = Substitute.For<IRepository<Invoice>>();
        var accountRepository = Substitute.For<IRepository<BillingAccount>>();
        accountRepository.GetByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);
        var paymentRepository = Substitute.For<IRepository<PaymentTransaction>>();
        paymentRepository.GetByIdAsync(payment.Id, Arg.Any<CancellationToken>()).Returns(payment);
        var currencyRepository = Substitute.For<IRepository<Currency>>();
        currencyRepository.GetByIdAsync(currency.Id, Arg.Any<CancellationToken>()).Returns(currency);
        var allocator = Substitute.For<IFinancialDocumentNumberAllocator>();
        allocator.AllocateAsync(tenantId, FinancialDocumentType.Receipt, "2026", Arg.Any<CancellationToken>()).Returns(9L);
        var transaction = Substitute.For<IUnitOfWorkTransaction>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(transaction);
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns<Task<int>>(_ =>
            throw new ReceiptAlreadyIssuedException("Concurrent receipt.", new InvalidOperationException()));
        var handler = new IssueReceiptHandler(
            receiptRepository,
            invoiceRepository,
            accountRepository,
            paymentRepository,
            currencyRepository,
            Substitute.For<IRepository<SubscriptionPurchase>>(),
            allocator,
            unitOfWork,
            new FixedTimeProvider(now),
            Substitute.For<ILogger<IssueReceiptHandler>>());
        var command = new IssueReceiptCommand(
            tenantId, account.Id, payment.Id, issuer, recipient, "Wallet funding", "wallet_funding");

        var result = await handler.HandleAsync(command, CancellationToken.None);

        result.ShouldNotBeNull();
        result.ReceiptId.ShouldBe(winner.Id);
        result.AlreadyExisted.ShouldBeTrue();
        await transaction.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
        unitOfWork.Received(1).DiscardChanges();
    }

    private sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => value;
    }
}
