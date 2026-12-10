using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using static BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_SettlingInvoice_WithAnotherPurchasePayment_Should
{
    [Fact]
    public void RejectPaymentForAnotherPurchaseWithIdenticalAccountAmountAndCurrency()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var plan = Plan(currency);
        var (purchaseA, paymentA) = Purchase(account, plan, stakeholderId);
        var (purchaseB, paymentB) = Purchase(account, plan, stakeholderId);
        var invoiceA = IssuedSubscriptionInvoice(account, purchaseA, paymentA, currency);
        var invoiceB = IssuedSubscriptionInvoice(account, purchaseB, paymentB, currency);
        var evidenceA = VerifiedSettlementEvidence.FromSucceededPayment(paymentA, Snapshot(currency), account, purchaseA);
        var evidenceB = VerifiedSettlementEvidence.FromSucceededPayment(paymentB, Snapshot(currency), account, purchaseB);
        evidenceA.Amount.ShouldBe(evidenceB.Amount);

        Should.Throw<AggregateStateException>(() => invoiceA.RecordFullSettlement(evidenceB, Now.AddHours(1)));
        invoiceA.Status.ShouldBe(InvoiceStatus.Issued);

        invoiceA.RecordFullSettlement(evidenceA, Now.AddHours(1)).ShouldBeTrue();
        Should.Throw<AggregateStateException>(() => invoiceB.RecordFullSettlement(evidenceA, Now.AddHours(1)));
        invoiceB.Status.ShouldBe(InvoiceStatus.Issued);
        Should.Throw<InvoiceSettlementConflictException>(() => invoiceA.RecordFullSettlement(evidenceB, Now.AddHours(2)));
        invoiceA.SettlementPaymentTransactionId.ShouldBe(paymentA.Id);
    }
}
