using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.Payments.Entities;
using static BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_AttributingInvoiceSource_WithMismatchedRecords_Should
{
    [Fact]
    public void RejectWrongBillingAccountTenantPaymentAndCurrency()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var plan = Plan(currency);
        var (purchase, payment) = Purchase(account, plan, stakeholderId);
        var (_, otherPayment) = Purchase(account, plan, stakeholderId);
        var sameTenantOtherAccount = TenantAccount(account.TenantId);
        var otherTenantAccount = TenantAccount(Guid.CreateVersion7());
        var dollar = Currency.Create("USD", "US Dollar", true);

        Should.Throw<AggregateStateException>(() => InvoiceSourceAttribution.ForSubscriptionPurchase(sameTenantOtherAccount, purchase, payment, Snapshot(currency)));
        Should.Throw<AggregateStateException>(() => InvoiceSourceAttribution.ForSubscriptionPurchase(otherTenantAccount, purchase, payment, Snapshot(currency)));
        Should.Throw<AggregateStateException>(() => InvoiceSourceAttribution.ForSubscriptionPurchase(account, purchase, otherPayment, Snapshot(currency)));
        Should.Throw<AggregateStateException>(() => InvoiceSourceAttribution.ForSubscriptionPurchase(account, purchase, payment, Snapshot(dollar)));

        var source = InvoiceSourceAttribution.ForSubscriptionPurchase(account, purchase, payment, Snapshot(currency));
        source.SourcePaymentTransactionId.ShouldBe(payment.Id);
        source.AgreedAmount.ShouldBe(PlanPriceMajorUnits);
        Should.Throw<AggregateStateException>(() => Invoice.CreateDraft(source, Snapshot(dollar)));
    }

    [Fact]
    public void RequireTheAgreedPurchaseAmountAndCurrentCurrencySnapshotAtIssuance()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId);
        var source = InvoiceSourceAttribution.ForSubscriptionPurchase(account, purchase, payment, Snapshot(currency));
        var underpriced = ReadyDraft(source, currency, PlanPriceMajorUnits - 0.01m);

        Should.Throw<AggregateStateException>(() => underpriced.Issue(source, Snapshot(currency), "2026", 1, Now, null));
        underpriced.Status.ShouldBe(InvoiceStatus.Draft);
        underpriced.PublicNumber.ShouldBeNull();

        var otherSource = External(account);
        Should.Throw<AggregateStateException>(() => ReadyDraft(source, currency).Issue(otherSource, Snapshot(currency), "2026", 1, Now, null));
    }

    [Fact]
    public void BoundExternalOperationReferences()
    {
        var account = TenantAccount(Guid.CreateVersion7());

        Should.Throw<ArgumentException>(() => InvoiceSourceAttribution.ForExternalBusinessOperation(account, " "));
        Should.Throw<ArgumentException>(() => InvoiceSourceAttribution.ForExternalBusinessOperation(
            account,
            new string('x', InvoiceSourceAttribution.MaxExternalSourceIdLength + 1)));
        InvoiceSourceAttribution.ForExternalBusinessOperation(account, " op-1 ").ExternalSourceId.ShouldBe("op-1");
    }
}
