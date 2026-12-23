using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using static BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_AttributingSubscriptionRenewalInvoice_Should
{
    [Fact]
    public void SettleOnlyFromAnAttemptBelongingToTheRenewal()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var plan = Plan(currency);
        var initialPayment = PaymentTransaction.Create(
            "initial",
            PaymentIntent.Subscription,
            Guid.CreateVersion7(),
            plan.GetPrice(BillingInterval.Monthly),
            currency.Id,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            stakeholderId,
            account.TenantId);
        var subscription = Subscription.CreatePending(
            account.TenantId,
            account.Id,
            plan.Id,
            BillingInterval.Monthly,
            true,
            Now.AddMonths(-1),
            Guid.CreateVersion7(),
            null);
        var purchase = SubscriptionPurchase.Create(
            account.TenantId,
            account.Id,
            subscription.Id,
            plan,
            BillingInterval.Monthly,
            initialPayment.Id,
            stakeholderId);
        var period = subscription.ActivateFromPayment(purchase, initialPayment.Id, Now.AddMonths(-1), purchase.Id);
        var renewal = SubscriptionRenewal.Create(subscription, period, stakeholderId, Now, TimeSpan.FromDays(7));
        var payment = PaymentTransaction.Create(
            "renewal",
            PaymentIntent.Subscription,
            Guid.CreateVersion7(),
            renewal.ExpectedPrice,
            renewal.CurrencyId,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            stakeholderId,
            renewal.TenantId);
        renewal.StartAttempt(Guid.CreateVersion7(), payment.Id, $"renewal-{renewal.Id:N}-1", Now);
        Succeed(payment, Now.AddMinutes(-1));
        var documentCurrency = Snapshot(currency);
        var source = InvoiceSourceAttribution.ForSubscriptionRenewal(account, renewal, documentCurrency);
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, documentCurrency, account, null, renewal);
        var invoice = Invoice.CreateDraft(source, documentCurrency);
        invoice.SetParties(Party("Issuer"), Party("Recipient"));
        invoice.AddLine("Subscription renewal", 1, source.AgreedAmount!.Value, 0, TaxSnapshot.NoTax());
        invoice.Issue(source, documentCurrency, "2026", 11, Now, Now.AddDays(7));

        invoice.RecordFullSettlement(evidence, Now).ShouldBeTrue();
        invoice.SubscriptionRenewalId.ShouldBe(renewal.Id);
        invoice.SourcePaymentTransactionId.ShouldBeNull();
        invoice.SettlementPaymentTransactionId.ShouldBe(payment.Id);
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
    }
}
