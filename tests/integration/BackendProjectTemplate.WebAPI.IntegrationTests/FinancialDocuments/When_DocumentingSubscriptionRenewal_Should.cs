using BackendProjectTemplate.Domain.FinancialDocuments;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_DocumentingSubscriptionRenewal_Should(ContainersFixture fixture)
    : FinancialDocumentWorkflowIntegrationTestBase(fixture)
{
    [Fact]
    public async Task IssueOneInvoiceDueAtTheCollectionDeadline()
    {
        var setup = await CreateRenewalAsync();

        await IssueRenewalInvoiceAsync(setup.RenewalId);
        await IssueRenewalInvoiceAsync(setup.RenewalId);

        var invoice = (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Issued);
        invoice.SourceType.ShouldBe(FinancialDocumentSourceType.SubscriptionRenewal);
        invoice.DueAtUtc!.Value.ShouldBe(setup.CollectionDeadlineUtc, TimeSpan.FromMilliseconds(1));
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
        (await CountOutboxAsync(".InvoiceIssued", invoice.Id)).ShouldBe(1);
    }

    [Fact]
    public async Task SettleTheRenewalInvoiceOnceAcrossRetriedAttempts()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        var failedPaymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Failed);
        var paymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Succeeded);

        await ProcessPaymentAsync(failedPaymentId);
        await ProcessPaymentAsync(paymentId);
        await ProcessPaymentAsync(paymentId);

        var invoice = (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(paymentId);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem().RelatedInvoiceId.ShouldBe(invoice.Id);
        (await ReceiptsForPaymentAsync(failedPaymentId)).ShouldBeEmpty();
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
    }

    [Fact]
    public async Task IssueAndSettleAtomicallyWhenPaymentSurfacesBeforeTheInvoice()
    {
        var setup = await CreateRenewalAsync();
        // The provider confirmed the payment before the renewal attempt itself was marked succeeded.
        var paymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Succeeded, markRenewalSucceeded: false);

        await ProcessPaymentAsync(paymentId);

        var invoice = (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(paymentId);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task IssueNoInvoiceOnceCollectionEndedUnpaid()
    {
        var setup = await CreateRenewalAsync(collectionEnded: true);

        await IssueRenewalInvoiceAsync(setup.RenewalId);

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task VoidTheUnpaidInvoiceOnlyOnceTheObligationIsExtinguished()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        await AddRenewalAttemptAsync(setup, AttemptOutcome.Unresolved);

        await MarkRenewalAsync(setup.RenewalId, renewal => renewal.MarkExhausted(DateTimeOffset.UtcNow));
        await VoidRenewalInvoiceAsync(setup.RenewalId);
        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Issued);

        await MarkRenewalAsync(setup.RenewalId, renewal =>
            renewal.Attempts.Single().MarkFailed("declined", "Card declined", DateTimeOffset.UtcNow, null));
        await VoidRenewalInvoiceAsync(setup.RenewalId);
        await VoidRenewalInvoiceAsync(setup.RenewalId);

        var invoice = (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Void);
        invoice.VoidedBy.ShouldBe(Application.FinancialDocuments.Workflows.FinancialDocumentWorkflowService.RenewalWorkflowActor);
    }

    [Fact]
    public async Task NeverVoidAPaidRenewalInvoice()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        var paymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Succeeded);
        await ProcessPaymentAsync(paymentId);

        await MarkRenewalAsync(setup.RenewalId, renewal => renewal.MarkCancelled(DateTimeOffset.UtcNow));
        await VoidRenewalInvoiceAsync(setup.RenewalId);

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Paid);
    }

    [Fact]
    public async Task SurfaceButNotDocumentALatePaymentAfterVoid()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        await MarkRenewalAsync(setup.RenewalId, renewal => renewal.MarkExhausted(DateTimeOffset.UtcNow));
        await VoidRenewalInvoiceAsync(setup.RenewalId);
        var latePaymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Succeeded, markRenewalSucceeded: false);

        await ProcessPaymentAsync(latePaymentId);

        var invoice = (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Void);
        invoice.SettlementPaymentTransactionId.ShouldBeNull();
        (await ReceiptsForPaymentAsync(latePaymentId)).ShouldBeEmpty();
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
    }

    [Fact]
    public async Task RejectDetachingAnInvoiceFromItsRenewalInTheDatabase()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        var invoiceId = (await InvoicesForRenewalAsync(setup.RenewalId)).Single().Id;

        var exception = await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE financial_documents."Invoices" SET "SubscriptionRenewalId" = NULL WHERE "Id" = {invoiceId}""")));

        exception.SqlState.ShouldNotBeNullOrEmpty();
        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
    }
}
