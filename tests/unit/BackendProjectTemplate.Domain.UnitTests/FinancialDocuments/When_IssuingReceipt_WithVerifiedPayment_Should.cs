using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using static BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_IssuingReceipt_WithVerifiedPayment_Should
{
    [Fact]
    public void SnapshotVerifiedCollectionWithoutClaimingAWalletCredit()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var topUp = WalletTopUp(account.TenantId, stakeholderId, currency.Id, 12_345m);
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(topUp, Snapshot(currency), account, null);

        var receipt = Receipt.IssueForVerifiedPayment(
            evidence, "2026", 7, Now, Party("Issuer"), Party("Recipient"), ReceiptIssuancePurpose.OriginalVerifiedPayment, null);

        receipt.PublicNumber.ShouldBe("RCT-2026-000007");
        receipt.AmountReceived.ShouldBe(123.45m);
        receipt.CurrencyCode.ShouldBe("NGN");
        receipt.CurrencyMinorUnitExponent.ShouldBe((byte)2);
        receipt.MonetaryRepresentationVersion.ShouldBe(Receipt.CurrentMonetaryRepresentationVersion);
        receipt.BillingAccountId.ShouldBe(account.Id);
        receipt.VerifiedPaymentAtUtc.ShouldBe(topUp.CompletedAtUtc!.Value);
        receipt.Description.ShouldBe("Payment received for wallet top-up");
        receipt.Description.ShouldNotContain("credited", Case.Insensitive);
        receipt.IsEquivalentTo(evidence, Party("Issuer"), Party("Recipient"), ReceiptIssuancePurpose.OriginalVerifiedPayment, null).ShouldBeTrue();
        receipt.IsEquivalentTo(evidence, Party("Other issuer"), Party("Recipient"), ReceiptIssuancePurpose.OriginalVerifiedPayment, null).ShouldBeFalse();
    }

    [Fact]
    public void RejectUnsupportedPurposesBackdatedIssuanceAndUnsettledRelatedInvoices()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId);
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, Snapshot(currency), account, purchase);
        var unpaidInvoice = IssuedSubscriptionInvoice(account, purchase, payment, currency);

        Should.Throw<ArgumentOutOfRangeException>(() => Receipt.IssueForVerifiedPayment(
            evidence, "2026", 1, Now, Party(), Party(), (ReceiptIssuancePurpose)2, null));
        Should.Throw<AggregateStateException>(() => Receipt.IssueForVerifiedPayment(
            evidence, "2026", 1, payment.CompletedAtUtc!.Value.AddSeconds(-1), Party(), Party(), ReceiptIssuancePurpose.OriginalVerifiedPayment, null));
        Should.Throw<AggregateStateException>(() => Receipt.IssueForVerifiedPayment(
            evidence, "2026", 1, Now, Party(), Party(), ReceiptIssuancePurpose.OriginalVerifiedPayment, unpaidInvoice));

        unpaidInvoice.RecordFullSettlement(evidence, Now.AddHours(1));
        var receipt = Receipt.IssueForVerifiedPayment(
            evidence, "2026", 1, Now.AddHours(1), Party(), Party(), ReceiptIssuancePurpose.OriginalVerifiedPayment, unpaidInvoice);
        receipt.RelatedInvoiceId.ShouldBe(unpaidInvoice.Id);
        receipt.Description.ShouldBe("Payment received for subscription purchase");
    }
}
