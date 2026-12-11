using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using static BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_TransitioningInvoiceLifecycle_Should
{
    [Fact]
    public void IssueBecomeOverdueAndRemainImmutable()
    {
        var (invoice, source, currency) = CreateReadyDraft();

        invoice.Issue(source, currency, "2026", 1, Now, Now.AddDays(1));
        invoice.PublicNumber.ShouldBe("INV-2026-000001");
        invoice.Status.ShouldBe(InvoiceStatus.Issued);
        invoice.LastStatusTransitionAtUtc.ShouldBe(Now);
        invoice.MarkOverdue(Now.AddDays(2)).ShouldBeTrue();
        invoice.MarkOverdue(Now.AddDays(3)).ShouldBeFalse();
        invoice.Status.ShouldBe(InvoiceStatus.Overdue);
        Should.Throw<AggregateStateException>(() => invoice.AddLine("Late mutation", 1, 1, 0, TaxSnapshot.NoTax()));
        Should.Throw<AggregateStateException>(() => invoice.Issue(source, currency, "2026", 2, Now, null));
    }

    [Fact]
    public void RejectIssueWithoutRequiredSnapshotOrLines()
    {
        var currencyRecord = Naira();
        var source = External(TenantAccount(Guid.CreateVersion7()));
        var invoice = Invoice.CreateDraft(source, Snapshot(currencyRecord));
        Should.Throw<AggregateStateException>(() => invoice.Issue(source, Snapshot(currencyRecord), "2026", 1, Now, null));
        invoice.SetParties(Party("Issuer"), Party("Recipient"));
        Should.Throw<AggregateStateException>(() => invoice.Issue(source, Snapshot(currencyRecord), "2026", 1, Now, null));
        Should.Throw<AggregateStateException>(() => invoice.EnsureIssuable(source, Snapshot(currencyRecord), Now, Now.AddSeconds(-1)));
    }

    [Fact]
    public void AllowPastDueDateOnlyWhenIssuedForVerifiedSettlement()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId);
        var source = InvoiceSourceAttribution.ForSubscriptionPurchase(account, purchase, payment, Snapshot(currency));
        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment, Snapshot(currency), account, purchase);
        var invoice = ReadyDraft(source, currency);

        Should.Throw<AggregateStateException>(() =>
            invoice.EnsureIssuable(source, Snapshot(currency), Now, Now.AddMinutes(-1)));
        invoice.Issue(source, Snapshot(currency), "2026", 10, Now, Now.AddMinutes(-1), evidence);
        invoice.RecordFullSettlement(evidence, Now).ShouldBeTrue();

        invoice.DueAtUtc.ShouldBe(Now.AddMinutes(-1));
        invoice.IssuedAtUtc.ShouldBe(Now);
        invoice.PaidAtUtc.ShouldBe(payment.CompletedAtUtc);
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        var unsupported = CreateReadyDraft();
        Should.Throw<AggregateStateException>(() =>
            unsupported.Invoice.EnsureIssuable(
                unsupported.Source,
                unsupported.Currency,
                Now,
                Now.AddMinutes(-1)));
    }

    [Fact]
    public void VoidOnlyUnpaidInvoicesWithBoundedMetadata()
    {
        var (invoice, source, currency) = CreateReadyDraft();
        invoice.Issue(source, currency, "2026", 9, Now, null);
        Should.Throw<ArgumentException>(() => invoice.Void("Duplicate", new string('a', Invoice.MaxVoidedByLength + 1), Now.AddMinutes(1)));
        Should.Throw<ArgumentException>(() => invoice.Void(new string('r', Invoice.MaxVoidReasonLength + 1), "administrator", Now.AddMinutes(1)));
        invoice.Void("Duplicate business request", "administrator", Now.AddMinutes(1)).ShouldBeTrue();
        invoice.Void("Duplicate business request", "administrator", Now.AddMinutes(2)).ShouldBeFalse();
        invoice.Status.ShouldBe(InvoiceStatus.Void);
        invoice.VoidedAtUtc.ShouldBe(invoice.LastStatusTransitionAtUtc);
        Should.Throw<AggregateStateException>(() => invoice.MarkOverdue(Now.AddDays(1)));
    }

    [Fact]
    public void RejectStateChangesRecordedBeforeThePreviousTransition()
    {
        var (invoice, source, currency) = CreateReadyDraft();
        invoice.Issue(source, currency, "2026", 3, Now, Now.AddDays(1));

        Should.Throw<AggregateStateException>(() => invoice.Void("Backdated", "administrator", Now.AddMinutes(-1)));
        invoice.MarkOverdue(Now.AddDays(2));
        Should.Throw<AggregateStateException>(() => invoice.Void("Backdated", "administrator", Now.AddDays(1)));
        invoice.Status.ShouldBe(InvoiceStatus.Overdue);
    }

    private static (Invoice Invoice, InvoiceSourceAttribution Source, FinancialDocumentCurrency Currency) CreateReadyDraft()
    {
        var currency = Naira();
        var source = External(TenantAccount(Guid.CreateVersion7()));
        return (ReadyDraft(source, currency, 1000), source, Snapshot(currency));
    }
}
