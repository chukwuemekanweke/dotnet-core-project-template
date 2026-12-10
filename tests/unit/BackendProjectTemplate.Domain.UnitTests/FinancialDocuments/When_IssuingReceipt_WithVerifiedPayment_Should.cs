using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_IssuingReceipt_WithVerifiedPayment_Should
{
    [Fact]
    public void SnapshotOnlyTheVerifiedAmountAndSource()
    {
        var tenantId = Guid.CreateVersion7();
        var currencyId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"), PaymentIntent.WalletTopUp, Guid.CreateVersion7(), 25_000,
            currencyId, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), tenantId);
        payment.MarkInitiated("provider-reference", null, now.AddHours(1), null);
        payment.MarkSucceeded(payment.ProviderReference, "verified", now);
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment);

        var receipt = Receipt.IssueFromVerifiedPayment(
            tenantId, Guid.CreateVersion7(), BillingAccountOwnerType.Stakeholder, "2026", 7,
            now.AddMinutes(1), evidence, "NGN", 2,
            DocumentPartySnapshot.Create("Issuer", "NG"), DocumentPartySnapshot.Create("Recipient", "NG"),
            "wallet_funding", null, "Wallet funding");

        receipt.PublicNumber.ShouldBe("RCT-2026-000007");
        receipt.AmountReceivedMinorUnits.ShouldBe(25_000);
        receipt.PaymentTransactionId.ShouldBe(payment.Id);
        receipt.ProviderReference.ShouldBe("provider-reference");
        receipt.Lines.ShouldHaveSingleItem().AmountMinorUnits.ShouldBe(25_000);
    }
}
