using BackendProjectTemplate.Domain.FinancialDocuments;

namespace BackendProjectTemplate.Domain.UnitTests.FinancialDocuments.Reading;

public sealed class When_ResolvingInvoiceDisplayStatus_Should
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void KeepIssuedInvoiceIssuedBeforeAndAtItsDueDate()
    {
        InvoiceDisplayStatusRules.Resolve(InvoiceStatus.Issued, Now.AddDays(1), Now).ShouldBe(InvoiceDisplayStatus.Issued);
        InvoiceDisplayStatusRules.Resolve(InvoiceStatus.Issued, Now, Now).ShouldBe(InvoiceDisplayStatus.Issued);
        InvoiceDisplayStatusRules.Resolve(InvoiceStatus.Issued, null, Now).ShouldBe(InvoiceDisplayStatus.Issued);
    }

    [Fact]
    public void ReportIssuedInvoiceOverdueAfterItsDueDate() =>
        InvoiceDisplayStatusRules.Resolve(InvoiceStatus.Issued, Now.AddTicks(-1), Now).ShouldBe(InvoiceDisplayStatus.Overdue);

    [Fact]
    public void KeepRecordedOverdueStatus() =>
        InvoiceDisplayStatusRules.Resolve(InvoiceStatus.Overdue, Now.AddDays(1), Now).ShouldBe(InvoiceDisplayStatus.Overdue);

    [Theory]
    [InlineData(InvoiceStatus.Paid, InvoiceDisplayStatus.Paid)]
    [InlineData(InvoiceStatus.Void, InvoiceDisplayStatus.Void)]
    [InlineData(InvoiceStatus.Draft, InvoiceDisplayStatus.Draft)]
    public void NeverReportClosedOrDraftInvoicesOverdue(InvoiceStatus status, InvoiceDisplayStatus expected) =>
        InvoiceDisplayStatusRules.Resolve(status, Now.AddDays(-30), Now).ShouldBe(expected);
}
