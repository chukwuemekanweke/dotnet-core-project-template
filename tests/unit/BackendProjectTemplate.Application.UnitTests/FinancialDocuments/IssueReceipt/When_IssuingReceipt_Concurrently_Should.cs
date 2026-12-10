using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using Shouldly;
using static BackendProjectTemplate.Application.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.IssueReceipt;

public sealed class When_IssuingReceipt_Concurrently_Should
{
    [Fact]
    public async Task ReturnTheEquivalentCommittedWinnerAfterRollingBack()
    {
        var (harness, account, payment, winner) = CreateLosingRace("Issuer");

        var result = await harness.Handler.HandleAsync(ReceiptHandlerHarness.Command(account, payment), CancellationToken.None);

        result.ShouldNotBeNull();
        result.ReceiptId.ShouldBe(winner.Id);
        result.AlreadyExisted.ShouldBeTrue();
        await harness.Transaction.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
        await harness.Transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        harness.UnitOfWork.Received(1).DiscardChanges();
    }

    [Fact]
    public async Task FailWhenTheWinnerHasDifferentImmutableDetails()
    {
        var (harness, account, payment, _) = CreateLosingRace("Another issuer");

        await Should.ThrowAsync<ReceiptIssuanceConflictException>(() =>
            harness.Handler.HandleAsync(ReceiptHandlerHarness.Command(account, payment), CancellationToken.None));

        await harness.Transaction.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PropagateUnexpectedPersistenceFailuresWithoutReconciling()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var payment = WalletTopUp(account.TenantId, stakeholderId, currency.Id);
        var harness = new ReceiptHandlerHarness(account, payment, currency);
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns<Task<int>>(_ => throw new InvalidOperationException("Database unavailable."));

        await Should.ThrowAsync<InvalidOperationException>(() =>
            harness.Handler.HandleAsync(ReceiptHandlerHarness.Command(account, payment), CancellationToken.None));

        await harness.Transaction.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
        harness.UnitOfWork.DidNotReceive().DiscardChanges();
    }

    [Fact]
    public async Task FailSafelyWhenTheInvoiceChangedWithoutACommittedReceipt()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId);
        var issued = IssuedSubscriptionInvoice(account, purchase, payment, currency);
        var harness = new ReceiptHandlerHarness(account, payment, currency, purchase);
        harness.InvoiceRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Invoice>>(), Arg.Any<CancellationToken>())
            .Returns(issued, (Invoice?)null);
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns<Task<int>>(_ => throw new FinancialDocumentConcurrencyException("Invoice changed concurrently."));

        await Should.ThrowAsync<ReceiptIssuanceConflictException>(() =>
            harness.Handler.HandleAsync(ReceiptHandlerHarness.Command(account, payment), CancellationToken.None));

        await harness.Transaction.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
        harness.UnitOfWork.Received(1).DiscardChanges();
    }

    private static (ReceiptHandlerHarness Harness, Domain.Payments.Entities.BillingAccount Account,
        Domain.Payments.Entities.PaymentTransaction Payment, Receipt Winner) CreateLosingRace(string winnerIssuer)
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var payment = WalletTopUp(account.TenantId, stakeholderId, currency.Id);
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, Snapshot(currency), account, null);
        var winner = Receipt.IssueForVerifiedPayment(
            evidence, "2026", 8, Now, Party(winnerIssuer), Party("Recipient"), ReceiptIssuancePurpose.OriginalVerifiedPayment, null);
        var harness = new ReceiptHandlerHarness(account, payment, currency);
        harness.ReceiptRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Receipt>>(), Arg.Any<CancellationToken>())
            .Returns((Receipt?)null, winner);
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns<Task<int>>(_ =>
            throw new ReceiptAlreadyIssuedException("Concurrent receipt.", new InvalidOperationException()));
        return (harness, account, payment, winner);
    }
}
