using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Exceptions;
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
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, 2);

        var receipt = Receipt.IssueFromVerifiedPayment(
            tenantId, Guid.CreateVersion7(), BillingAccountOwnerType.Stakeholder, "2026", 7,
            now.AddMinutes(1), evidence, "NGN", 2,
            DocumentPartySnapshot.Create("Issuer", "NG"), DocumentPartySnapshot.Create("Recipient", "NG"),
            "wallet_funding", null, "Wallet funding");

        receipt.PublicNumber.ShouldBe("RCT-2026-000007");
        receipt.AmountReceived.ShouldBe(250.00m);
        receipt.PaymentTransactionId.ShouldBe(payment.Id);
        receipt.ProviderReference.ShouldBe("provider-reference");
        receipt.Description.ShouldBe("Wallet funding");
    }

    [Fact]
    public void RejectFractionalMinorUnitsAndUnsupportedCurrencyPrecision()
    {
        var now = DateTimeOffset.UtcNow;
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"), PaymentIntent.WalletTopUp, Guid.CreateVersion7(), 1000.5m,
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        payment.MarkInitiated("provider-reference", null, now.AddHours(1), null);
        payment.MarkSucceeded(payment.ProviderReference, "verified", now);

        Should.Throw<AggregateStateException>(() => VerifiedSettlementEvidence.FromSucceededPayment(payment, 2));
        var wholePayment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"), PaymentIntent.WalletTopUp, Guid.CreateVersion7(), 1000m,
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        wholePayment.MarkInitiated("provider-reference-2", null, now.AddHours(1), null);
        wholePayment.MarkSucceeded(wholePayment.ProviderReference, "verified", now);
        Should.Throw<AggregateStateException>(() => VerifiedSettlementEvidence.FromSucceededPayment(wholePayment, 10));
    }
}
