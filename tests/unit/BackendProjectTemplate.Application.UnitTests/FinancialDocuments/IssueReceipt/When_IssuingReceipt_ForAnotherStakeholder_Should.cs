using BackendProjectTemplate.Domain.FinancialDocuments;
using Shouldly;
using static BackendProjectTemplate.Application.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.IssueReceipt;

public sealed class When_IssuingReceipt_ForAnotherStakeholder_Should
{
    [Fact]
    public async Task RejectSameTenantCrossStakeholderAttribution()
    {
        var currency = Naira();
        var account = StakeholderAccount(Guid.CreateVersion7(), Guid.CreateVersion7());
        var payment = WalletTopUp(account.TenantId, Guid.CreateVersion7(), currency.Id);
        var harness = new ReceiptHandlerHarness(account, payment, currency);

        var result = await harness.Handler.HandleAsync(ReceiptHandlerHarness.Command(account, payment), CancellationToken.None);

        result.ShouldBeNull();
        await harness.UnitOfWork.DidNotReceive().BeginTransactionAsync(Arg.Any<CancellationToken>());
        await harness.Allocator.DidNotReceive().AllocateAsync(
            Arg.Any<Guid>(), Arg.Any<FinancialDocumentType>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectCrossTenantPayments()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var payment = WalletTopUp(Guid.CreateVersion7(), stakeholderId, currency.Id);
        var harness = new ReceiptHandlerHarness(account, payment, currency);

        var result = await harness.Handler.HandleAsync(ReceiptHandlerHarness.Command(account, payment), CancellationToken.None);

        result.ShouldBeNull();
        await harness.UnitOfWork.DidNotReceive().BeginTransactionAsync(Arg.Any<CancellationToken>());
    }
}
