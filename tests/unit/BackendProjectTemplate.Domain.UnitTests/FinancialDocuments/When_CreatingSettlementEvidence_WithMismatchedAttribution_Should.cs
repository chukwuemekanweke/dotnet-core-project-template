using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using static BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_CreatingSettlementEvidence_WithMismatchedAttribution_Should
{
    [Fact]
    public void RejectCrossTenantAndOtherStakeholderWalletTopUps()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var crossTenant = WalletTopUp(Guid.CreateVersion7(), stakeholderId, currency.Id);
        var otherStakeholder = WalletTopUp(account.TenantId, Guid.CreateVersion7(), currency.Id);
        var tenantAccount = TenantAccount(account.TenantId);
        var own = WalletTopUp(account.TenantId, stakeholderId, currency.Id);

        Should.Throw<AggregateStateException>(() => VerifiedSettlementEvidence.FromSucceededPayment(crossTenant, Snapshot(currency), account, null));
        Should.Throw<AggregateStateException>(() => VerifiedSettlementEvidence.FromSucceededPayment(otherStakeholder, Snapshot(currency), account, null));
        Should.Throw<AggregateStateException>(() => VerifiedSettlementEvidence.FromSucceededPayment(own, Snapshot(currency), tenantAccount, null));
        VerifiedSettlementEvidence.FromSucceededPayment(own, Snapshot(currency), account, null).BillingAccountId.ShouldBe(account.Id);
    }

    [Fact]
    public void RejectWrongBillingAccountWrongPurchaseAndRenewalPayments()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var otherAccount = TenantAccount(account.TenantId);
        var plan = Plan(currency);
        var (purchaseA, paymentA) = Purchase(account, plan, stakeholderId);
        var (purchaseB, _) = Purchase(account, plan, stakeholderId);

        Should.Throw<AggregateStateException>(() => VerifiedSettlementEvidence.FromSucceededPayment(paymentA, Snapshot(currency), otherAccount, purchaseA));
        Should.Throw<AggregateStateException>(() => VerifiedSettlementEvidence.FromSucceededPayment(paymentA, Snapshot(currency), account, purchaseB));

        // A renewal charge has no initial purchase; it is rejected rather than attributed to a fabricated one.
        Should.Throw<AggregateStateException>(() => VerifiedSettlementEvidence.FromSucceededPayment(paymentA, Snapshot(currency), account, null));
    }

    [Fact]
    public void RejectCurrencyThatDoesNotMatchThePayment()
    {
        var naira = Naira();
        var dollar = BackendProjectTemplate.Domain.Payments.Entities.Currency.Create("USD", "US Dollar", true);
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var topUp = WalletTopUp(account.TenantId, stakeholderId, naira.Id);

        Should.Throw<AggregateStateException>(() => VerifiedSettlementEvidence.FromSucceededPayment(topUp, Snapshot(dollar), account, null));
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(topUp, Snapshot(naira), account, null);
        evidence.Currency.CurrencyCode.ShouldBe("NGN");
        evidence.Currency.MinorUnitExponent.ShouldBe((byte)2);
        evidence.Amount.ShouldBe(50.00m);
    }
}
