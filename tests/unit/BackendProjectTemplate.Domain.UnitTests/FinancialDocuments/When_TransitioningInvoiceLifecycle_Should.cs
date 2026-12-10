using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments;

public sealed class When_TransitioningInvoiceLifecycle_Should
{
    [Fact]
    public void IssueBecomeOverdueAndRemainImmutable()
    {
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var invoice = CreateReadyDraft();

        invoice.Issue("2026", 1, now, now.AddDays(1));
        invoice.PublicNumber.ShouldBe("INV-2026-000001");
        invoice.Status.ShouldBe(InvoiceStatus.Issued);
        invoice.MarkOverdue(now.AddDays(2)).ShouldBeTrue();
        invoice.MarkOverdue(now.AddDays(3)).ShouldBeFalse();
        invoice.Status.ShouldBe(InvoiceStatus.Overdue);
        Should.Throw<AggregateStateException>(() => invoice.AddLine("Late mutation", 1, 1, 0, TaxSnapshot.NoTax()));
        Should.Throw<AggregateStateException>(() => invoice.Issue("2026", 2, now, null));
    }

    [Fact]
    public void RejectIssueWithoutRequiredSnapshotOrLines()
    {
        var invoice = CreateDraft();
        Should.Throw<AggregateStateException>(() => invoice.Issue("2026", 1, DateTimeOffset.UtcNow, null));
        invoice.SetParties(Party("Issuer"), Party("Recipient"));
        Should.Throw<AggregateStateException>(() => invoice.Issue("2026", 1, DateTimeOffset.UtcNow, null));
    }

    [Fact]
    public void VoidOnlyUnpaidInvoices()
    {
        var now = DateTimeOffset.UtcNow;
        var invoice = CreateReadyDraft();
        invoice.Issue("2026", 9, now, null);
        invoice.Void("Duplicate business request", "administrator", now.AddMinutes(1)).ShouldBeTrue();
        invoice.Void("Duplicate business request", "administrator", now.AddMinutes(2)).ShouldBeFalse();
        invoice.Status.ShouldBe(InvoiceStatus.Void);
        Should.Throw<AggregateStateException>(() => invoice.MarkOverdue(now.AddDays(1)));
    }

    private static Invoice CreateReadyDraft()
    {
        var invoice = CreateDraft();
        invoice.SetParties(Party("Issuer"), Party("Recipient"));
        invoice.AddLine("Subscription", 1, 1000, 0, TaxSnapshot.NoTax());
        return invoice;
    }

    private static Invoice CreateDraft() => Invoice.CreateDraft(
        Guid.CreateVersion7(), Guid.CreateVersion7(), BillingAccountOwnerType.Tenant,
        Guid.CreateVersion7(), "NGN", 2, FinancialDocumentSourceType.ExternalBusinessOperation,
        externalSourceId: Guid.CreateVersion7().ToString("N"));

    private static DocumentPartySnapshot Party(string name) => DocumentPartySnapshot.Create(name, "NG");
}
