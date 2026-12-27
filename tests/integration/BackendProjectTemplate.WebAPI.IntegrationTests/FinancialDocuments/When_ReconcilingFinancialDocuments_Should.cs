using BackendProjectTemplate.Domain.FinancialDocuments;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_ReconcilingFinancialDocuments_Should(ContainersFixture fixture)
    : FinancialDocumentWorkflowIntegrationTestBase(fixture)
{
    private const string PaymentCommandType = ".GenerateFinancialDocumentsForPaymentCommand";
    private const string RenewalInvoiceCommandType = ".IssueSubscriptionRenewalInvoiceCommand";
    private const string RenewalVoidCommandType = ".VoidSubscriptionRenewalInvoiceCommand";

    [Fact]
    public async Task ReRequestPaymentsUsingTenantOrProjectIssuerProfilesUntilTheyAreDocumented()
    {
        var eligiblePaymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);
        var foreignPaymentId = await CreateWalletTopUpAsync(ForeignTenantId, ForeignStakeholderId);

        await ReconcileAsync();
        (await CountOutboxAsync(PaymentCommandType, eligiblePaymentId)).ShouldBe(1);
        (await CountOutboxAsync(PaymentCommandType, foreignPaymentId)).ShouldBe(1);

        await ProcessPaymentAsync(eligiblePaymentId);
        await MarkReconciliationOutboxSentAsync(foreignPaymentId);
        await ReconcileAsync();
        (await CountOutboxAsync(PaymentCommandType, eligiblePaymentId)).ShouldBe(1);
        (await CountOutboxAsync(PaymentCommandType, foreignPaymentId)).ShouldBe(2);
    }

    [Fact]
    public async Task NotReRequestHistoricalPayments()
    {
        await ConfigureTenantAsync(enabled: true, DateTimeOffset.UtcNow.AddDays(1));
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);

        await ReconcileAsync();

        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(0);
    }

    [Fact]
    public async Task NotReRequestAWalletPaymentWhoseCreditCannotSatisfyTheReceipt()
    {
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);
        await ExecuteSqlAsync($"""UPDATE payments."WalletTransactions" SET "Amount" = 1 WHERE "PaymentTransactionId" = {paymentId}""");

        await ReconcileAsync();

        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(0);
    }

    [Fact]
    public async Task ReRequestAnInitialPurchaseWithOnlyADraftInvoiceAndConvergeOnReplay()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId, StakeholderAccountId, StakeholderId, expiresAtUtc: DateTimeOffset.UtcNow.AddMinutes(30));
        await CreateSubscriptionDraftAsync(purchaseId);

        await ReconcileAsync();
        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(1);

        await ProcessPaymentAsync(paymentId);
        await ReconcileAsync();

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Paid);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(1);
    }

    [Fact]
    public async Task ReRequestAnIssuedButUnsettledPurchaseInvoice()
    {
        var expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId, StakeholderAccountId, StakeholderId, expiresAtUtc: expiresAtUtc);
        await IssueDraftAsync(await CreateSubscriptionDraftAsync(purchaseId), expiresAtUtc);

        await ReconcileAsync();

        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(1);
    }

    [Fact]
    public async Task ReRequestAMissingReceiptOfASettledPurchase()
    {
        var expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId, StakeholderAccountId, StakeholderId, expiresAtUtc: expiresAtUtc);
        await IssueDraftAsync(await CreateSubscriptionDraftAsync(purchaseId), expiresAtUtc, paymentId);

        await ReconcileAsync();

        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(1);
    }

    [Fact]
    public async Task LeaveAPaymentAgainstAVoidedPurchaseInvoiceForManualRecovery()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        await VoidInvoiceAsync(await CreateSubscriptionDraftAsync(purchaseId));

        await ReconcileAsync();

        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(0);
    }

    [Fact]
    public async Task ReRequestARenewalWithoutAnInvoice()
    {
        var setup = await CreateRenewalAsync();

        await ReconcileAsync();

        (await CountOutboxAsync(RenewalInvoiceCommandType, setup.RenewalId)).ShouldBe(1);
    }

    [Fact]
    public async Task ReRequestARenewalWithOnlyADraftUntilItIsIssued()
    {
        var setup = await CreateRenewalAsync();
        await CreateRenewalDraftAsync(setup.RenewalId);

        await ReconcileAsync();
        (await CountOutboxAsync(RenewalInvoiceCommandType, setup.RenewalId)).ShouldBe(1);

        await IssueRenewalInvoiceAsync(setup.RenewalId);
        await ReconcileAsync();

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Issued);
        (await CountOutboxAsync(RenewalInvoiceCommandType, setup.RenewalId)).ShouldBe(1);
    }

    [Fact]
    public async Task ReRequestTheSettlementAndReceiptOfAPaidRenewal()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        var paymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Succeeded);

        await ReconcileAsync();
        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(1);
        (await CountOutboxAsync(RenewalInvoiceCommandType, setup.RenewalId)).ShouldBe(0);

        await ProcessPaymentAsync(paymentId);
        await ReconcileAsync();
        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(1);
    }

    [Fact]
    public async Task ReRequestTheVoidOfAnExtinguishedRenewalsInvoice()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        await MarkRenewalAsync(setup.RenewalId, renewal => renewal.MarkExhausted(DateTimeOffset.UtcNow));

        await ReconcileAsync();
        (await CountOutboxAsync(RenewalVoidCommandType, setup.RenewalId)).ShouldBe(1);

        await VoidRenewalInvoiceAsync(setup.RenewalId);
        await ReconcileAsync();
        (await CountOutboxAsync(RenewalVoidCommandType, setup.RenewalId)).ShouldBe(1);
    }

    [Fact]
    public async Task NotDuplicateARequestThatRemainsUndispatchedAfterTheRecheckDelay()
    {
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);

        await ReconcileAsync(recheckDelay: TimeSpan.Zero);
        await ReconcileAsync(recheckDelay: TimeSpan.Zero);

        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(1);
    }

    [Fact]
    public async Task SuppressAPermanentlyFailingOperationAndResumeOnceItsRequestIsReset()
    {
        await ConfigureTenantAsync(enabled: true, ActivationBoundaryUtc, explicitNoTaxApproved: false);
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);

        for (var pass = 0; pass < 4; pass++)
        {
            await ReconcileAsync(maxRequests: 2);
            await MarkReconciliationOutboxSentAsync(paymentId);
        }

        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(2);
        await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        // Operator remediation: fix the configuration, then reset the operation's request record.
        await ConfigureTenantAsync(enabled: true, ActivationBoundaryUtc);
        await ExecuteAsync(db => db.FinancialDocumentReconciliationRequests
            .Where(item => item.SourceId == paymentId)
            .ExecuteDeleteAsync());
        await ReconcileAsync(maxRequests: 2);
        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(3);

        await ProcessPaymentAsync(paymentId);
        await ReconcileAsync(maxRequests: 2);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        (await CountOutboxAsync(PaymentCommandType, paymentId)).ShouldBe(3);
    }

    [Fact]
    public async Task ProgressPastOlderFailingOperationsInLaterBatches()
    {
        var olderPaymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);
        var newerPaymentId = await CreateWalletTopUpAsync(TenantId, OtherStakeholderId);

        await ReconcileAsync(maxRequests: 1, batchSize: 1);
        (await CountOutboxAsync(PaymentCommandType, olderPaymentId)).ShouldBe(1);
        (await CountOutboxAsync(PaymentCommandType, newerPaymentId)).ShouldBe(0);

        // The older operation is never documented (its batch slot is not reused once its budget is spent).
        await ReconcileAsync(maxRequests: 1, batchSize: 1);

        (await CountOutboxAsync(PaymentCommandType, olderPaymentId)).ShouldBe(1);
        (await CountOutboxAsync(PaymentCommandType, newerPaymentId)).ShouldBe(1);
        (await QueryAsync(db => db.FinancialDocumentReconciliationRequests.CountAsync(item =>
            item.TenantId == TenantId && item.Operation == FinancialDocumentReconciliationOperation.PaymentDocuments)))
            .ShouldBe(2);
    }

    private Task MarkReconciliationOutboxSentAsync(Guid sourceId) =>
        ExecuteAsync(db => db.OutboxMessages
            .Where(message =>
                message.Type.EndsWith(PaymentCommandType) &&
                message.Payload.Contains(sourceId.ToString()) &&
                message.SentAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                message => message.SentAtUtc,
                DateTimeOffset.UtcNow)));
}
