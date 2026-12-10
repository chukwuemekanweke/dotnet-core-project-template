using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using static BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_SettlingInvoice_WithVerifiedPayment_Should
{
    [Fact]
    public void SettleOnlyWithItsVerifiedSourcePaymentAndStayIdempotent()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId);
        var invoice = IssuedSubscriptionInvoice(account, purchase, payment, currency);
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, Snapshot(currency), account, purchase);
        var recordedAt = Now.AddHours(1);

        invoice.RecordFullSettlement(evidence, recordedAt).ShouldBeTrue();

        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(payment.Id);
        invoice.PaidAtUtc.ShouldBe(payment.CompletedAtUtc);
        invoice.LastStatusTransitionAtUtc.ShouldBe(recordedAt);
        invoice.RecordFullSettlement(evidence, recordedAt.AddMinutes(1)).ShouldBeFalse();
        Should.Throw<AggregateStateException>(() => invoice.Void("Not a reversal", "admin", recordedAt.AddMinutes(1)));
    }

    [Fact]
    public void RejectPendingPaymentsAndBackdatedRecording()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (pendingPurchase, pendingPayment) = Purchase(account, Plan(currency), stakeholderId, succeeded: false);
        Should.Throw<AggregateStateException>(() =>
            VerifiedSettlementEvidence.FromSucceededPayment(pendingPayment, Snapshot(currency), account, pendingPurchase));

        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId);
        var invoice = IssuedSubscriptionInvoice(account, purchase, payment, currency);
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, Snapshot(currency), account, purchase);

        Should.Throw<AggregateStateException>(() => invoice.RecordFullSettlement(evidence, Now.AddMinutes(-1)));
        invoice.Status.ShouldBe(InvoiceStatus.Issued);
    }

    [Fact]
    public void RejectSettlingExternalOperationInvoicesWithoutAPaymentBinding()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var source = External(account);
        var invoice = ReadyDraft(source, currency, 50.00m);
        invoice.Issue(source, Snapshot(currency), "2026", 1, Now, null);
        var topUp = WalletTopUp(account.TenantId, stakeholderId, currency.Id, 5_000m);
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(topUp, Snapshot(currency), account, null);

        Should.Throw<AggregateStateException>(() => invoice.RecordFullSettlement(evidence, Now.AddHours(1)));
        invoice.Status.ShouldBe(InvoiceStatus.Issued);
    }
}
