using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_SettlingInvoice_WithVerifiedPayment_Should
{
    [Fact]
    public void RequireTrustedExactTenantCurrencyAndAmountEvidence()
    {
        var tenantId = Guid.CreateVersion7();
        var currencyId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var invoice = Invoice.CreateDraft(
            tenantId, Guid.CreateVersion7(), BillingAccountOwnerType.Tenant, currencyId, "NGN", 2,
            FinancialDocumentSourceType.ExternalBusinessOperation,
            externalSourceId: Guid.CreateVersion7().ToString("N"));
        invoice.SetParties(DocumentPartySnapshot.Create("Issuer", "NG"), DocumentPartySnapshot.Create("Recipient", "NG"));
        invoice.AddLine("Service", 1, 10.00m, 0, TaxSnapshot.NoTax());
        invoice.Issue("2026", 1, now, null);

        Should.Throw<AggregateStateException>(() => VerifiedSettlementEvidence.FromSucceededPayment(
            CreatePayment(tenantId, currencyId, 1000, now, succeeded: false), 2));
        var wrongAmount = VerifiedSettlementEvidence.FromSucceededPayment(CreatePayment(tenantId, currencyId, 999, now, true), 2);
        Should.Throw<AggregateStateException>(() => invoice.RecordFullSettlement(wrongAmount));

        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(CreatePayment(tenantId, currencyId, 1000, now, true), 2);
        invoice.RecordFullSettlement(evidence).ShouldBeTrue();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(evidence.PaymentTransactionId);
        invoice.RecordFullSettlement(evidence).ShouldBeFalse();
        Should.Throw<AggregateStateException>(() => invoice.Void("Not a reversal", "admin", now.AddMinutes(1)));
    }

    private static PaymentTransaction CreatePayment(
        Guid tenantId,
        Guid currencyId,
        decimal amount,
        DateTimeOffset now,
        bool succeeded)
    {
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"), PaymentIntent.WalletTopUp, Guid.CreateVersion7(), amount,
            currencyId, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), tenantId);
        payment.MarkInitiated(Guid.CreateVersion7().ToString("N"), null, now.AddHours(1), null);
        if (succeeded)
        {
            payment.MarkSucceeded(payment.ProviderReference, "verified", now);
        }
        return payment;
    }
}
