using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using Shouldly;
using static BackendProjectTemplate.Application.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.IssueReceipt;

public sealed class When_IssuingReceipt_WithVerifiedPayment_Should
{
    [Fact]
    public async Task UsePersistedPaymentTruthAndCommitReceipt()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var payment = WalletTopUp(account.TenantId, stakeholderId, currency.Id);
        var harness = new ReceiptHandlerHarness(account, payment, currency);

        var result = await harness.Handler.HandleAsync(ReceiptHandlerHarness.Command(account, payment), CancellationToken.None);

        result.ShouldNotBeNull().PublicNumber.ShouldBe("RCT-2026-000003");
        result.AlreadyExisted.ShouldBeFalse();
        await harness.ReceiptRepository.Received(1).AddAsync(
            Arg.Is<Receipt>(receipt => receipt.AmountReceived == 50.00m
                                       && receipt.PaymentTransactionId == payment.Id
                                       && receipt.RelatedInvoiceId == null),
            Arg.Any<CancellationToken>());
        await harness.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await harness.Transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SettleOnlyTheInvoiceOfThePaymentsOwnPurchase()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId);
        var invoice = IssuedSubscriptionInvoice(account, purchase, payment, currency);
        var harness = new ReceiptHandlerHarness(account, payment, currency, purchase);
        harness.InvoiceRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Invoice>>(), Arg.Any<CancellationToken>())
            .Returns(invoice);

        var result = await harness.Handler.HandleAsync(ReceiptHandlerHarness.Command(account, payment), CancellationToken.None);

        result.ShouldNotBeNull();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(payment.Id);
        await harness.ReceiptRepository.Received(1).AddAsync(
            Arg.Is<Receipt>(receipt => receipt.RelatedInvoiceId == invoice.Id && receipt.Description == "Payment received for subscription purchase"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectRenewalPaymentsWithoutAnInitialPurchase()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (_, payment) = Purchase(account, Plan(currency), stakeholderId);
        var harness = new ReceiptHandlerHarness(account, payment, currency, purchase: null);

        var result = await harness.Handler.HandleAsync(ReceiptHandlerHarness.Command(account, payment), CancellationToken.None);

        result.ShouldBeNull();
        await harness.UnitOfWork.DidNotReceive().BeginTransactionAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectUnknownIssuancePurposesBeforeLoadingAnything()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var payment = WalletTopUp(account.TenantId, stakeholderId, currency.Id);
        var harness = new ReceiptHandlerHarness(account, payment, currency);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => harness.Handler.HandleAsync(
            ReceiptHandlerHarness.Command(account, payment, purpose: (ReceiptIssuancePurpose)2),
            CancellationToken.None));

        await harness.PaymentRepository.DidNotReceive()
            .FirstOrDefaultAsync(Arg.Any<ISpecification<Domain.Payments.Entities.PaymentTransaction>>(), Arg.Any<CancellationToken>());
        await harness.Allocator.DidNotReceive().AllocateAsync(
            Arg.Any<Guid>(), Arg.Any<FinancialDocumentType>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
