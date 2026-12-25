using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using static BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_IssuingInvoice_Retrospectively_Should
{
    [Fact]
    public void PreserveIssuanceDueAndPaymentInstantsForAnAlreadyPaidPurchase()
    {
        // Payment expires at 12:00, succeeds at 11:55, and is documented at 12:05.
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId, succeeded: false);
        payment.MarkInitiated("provider", null, Now, null);
        payment.MarkSucceeded("provider", "verified", Now.AddMinutes(-5));
        var source = InvoiceSourceAttribution.ForSubscriptionPurchase(account, purchase, payment, Snapshot(currency));
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, Snapshot(currency), account, purchase);
        var invoice = ReadyDraft(source, currency);
        var issuedAt = Now.AddMinutes(5);

        invoice.Issue(source, Snapshot(currency), "2026", 1, issuedAt, payment.ExpiresAtUtc, evidence);
        invoice.RecordFullSettlement(evidence, issuedAt);

        invoice.IssuedAtUtc.ShouldBe(issuedAt);
        invoice.DueAtUtc.ShouldBe(Now);
        invoice.PaidAtUtc.ShouldBe(Now.AddMinutes(-5));
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
    }

    [Fact]
    public void RejectEvidenceFromAnotherPurchase()
    {
        var currency = Naira();
        var plan = Plan(currency);
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, plan, stakeholderId);
        var (otherPurchase, otherPayment) = Purchase(account, plan, stakeholderId);
        var source = InvoiceSourceAttribution.ForSubscriptionPurchase(account, purchase, payment, Snapshot(currency));
        var otherEvidence = VerifiedSettlementEvidence.FromSucceededPayment(otherPayment, Snapshot(currency), account, otherPurchase);
        var invoice = ReadyDraft(source, currency);

        Should.Throw<AggregateStateException>(() =>
            invoice.EnsureIssuable(source, Snapshot(currency), Now, Now.AddMinutes(-1), otherEvidence));
        invoice.Status.ShouldBe(InvoiceStatus.Draft);
    }

    [Fact]
    public void RequireSettlementForAPastDueRenewalInvoice()
    {
        var (renewal, account, currency, payment) = RenewalWithAttempt();
        var source = InvoiceSourceAttribution.ForSubscriptionRenewal(account, renewal, Snapshot(currency));
        var invoice = Invoice.CreateDraft(source, Snapshot(currency));
        invoice.SetParties(Party("Issuer"), Party("Recipient"));
        invoice.AddLine("Subscription renewal", 1, source.AgreedAmount!.Value, 0, TaxSnapshot.NoTax());
        var lateIssuance = renewal.CollectionDeadlineUtc!.Value.AddHours(1);

        Should.Throw<AggregateStateException>(() =>
            invoice.EnsureIssuable(source, Snapshot(currency), lateIssuance, renewal.CollectionDeadlineUtc));

        Succeed(payment, Now.AddMinutes(1));
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, Snapshot(currency), account, null, renewal);
        invoice.Issue(source, Snapshot(currency), "2026", 1, lateIssuance, renewal.CollectionDeadlineUtc, evidence);
        invoice.RecordFullSettlement(evidence, lateIssuance).ShouldBeTrue();
        invoice.DueAtUtc.ShouldBe(renewal.CollectionDeadlineUtc);
    }

    [Fact]
    public void FixTheRenewalCollectionDeadlineWhenTheObligationIsCreated()
    {
        var (renewal, _, _, _) = RenewalWithAttempt();

        renewal.CollectionDeadlineUtc.ShouldBe(renewal.TargetPeriodStartUtc.AddDays(7));
    }

    [Fact]
    public void TreatOnlyConclusivelyUnpaidRenewalsAsExtinguished()
    {
        var (renewal, _, _, _) = RenewalWithAttempt();
        renewal.IsObligationExtinguished.ShouldBeFalse();
        renewal.HasUnresolvedAttempt.ShouldBeTrue();

        renewal.MarkExhausted(Now);
        renewal.IsObligationExtinguished.ShouldBeFalse();

        renewal.Attempts.Single().MarkFailed("declined", "Declined", Now, null);
        renewal.IsObligationExtinguished.ShouldBeTrue();
    }

    [Fact]
    public void NeverTreatAPaidRenewalAsExtinguished()
    {
        var (renewal, _, _, _) = RenewalWithAttempt();
        renewal.Attempts.Single().MarkSucceeded(Now);

        renewal.MarkCancelled(Now);

        renewal.IsObligationExtinguished.ShouldBeFalse();
    }

    private static (SubscriptionRenewal Renewal, BillingAccount Account, Currency Currency, PaymentTransaction Payment) RenewalWithAttempt()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var plan = Plan(currency);
        var (purchase, initialPayment) = Purchase(account, plan, stakeholderId);
        var subscription = Subscription.CreatePending(
            account.TenantId, account.Id, plan.Id, BillingInterval.Monthly, true, Now.AddMonths(-1), Guid.CreateVersion7(), null);
        var linkedPurchase = SubscriptionPurchase.Create(
            account.TenantId, account.Id, subscription.Id, plan, BillingInterval.Monthly, initialPayment.Id, stakeholderId);
        var period = subscription.ActivateFromPayment(linkedPurchase, initialPayment.Id, Now.AddMonths(-1), purchase.Id);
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
        return (renewal, account, currency, payment);
    }
}
