extern alias consumer;

using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using consumer::BackendProjectTemplate.Consumer.FinancialDocuments;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_DocumentingSubscriptionRenewal_Should(ContainersFixture fixture)
    : FinancialDocumentWorkflowIntegrationTestBase(fixture)
{
    [Fact]
    public async Task RejectAStoredPayerFromAnotherTenant()
    {
        var setup = await CreateRenewalAsync();
        var failure = await Should.ThrowAsync<PostgresException>(() => ExecuteSqlAsync($"""
            UPDATE payments."SubscriptionRenewals" SET "PayerStakeholderId" = {ForeignStakeholderId}
             WHERE "Id" = {setup.RenewalId}
            """));
        failure.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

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
    public async Task IssueAnInterruptedRenewalDraft()
    {
        var setup = await CreateRenewalAsync();
        var draftId = await CreateRenewalDraftAsync(setup.RenewalId);

        await IssueRenewalInvoiceAsync(setup.RenewalId);

        var invoice = (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
        invoice.Id.ShouldBe(draftId);
        invoice.Status.ShouldBe(InvoiceStatus.Issued);
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
    }

    [Fact]
    public async Task ConvergeOnOneRenewalInvoiceUnderConcurrentIssuance()
    {
        var setup = await CreateRenewalAsync();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            try
            {
                await IssueRenewalInvoiceAsync(setup.RenewalId);
                return (Exception?)null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }));
        outcomes.ShouldContain(outcome => outcome == null);
        outcomes.ShouldAllBe(outcome =>
            outcome == null || !(outcome is Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions.CannotProcessMessageNonTransientException));
        await IssueRenewalInvoiceAsync(setup.RenewalId);

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Issued);
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
    }

    [Fact]
    public async Task SettleTheRenewalInvoiceOnceAcrossRetriedAttempts()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        var failedPaymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Failed);
        var paymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Succeeded);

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
    public async Task DeadLetterAFailedAttemptsPayment()
    {
        var setup = await CreateRenewalAsync();
        var failedPaymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Failed);

        await ShouldDeadLetterAsync(PaymentCommand(failedPaymentId, TenantId));

        (await ReceiptsForPaymentAsync(failedPaymentId)).ShouldBeEmpty();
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
    public async Task DeadLetterAPaymentWhoseInvoiceWasSettledByAnotherPayment()
    {
        var setup = await CreateRenewalAsync();
        var paymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Succeeded);
        await ProcessPaymentAsync(paymentId);
        // A second collection for the same obligation that the provider also reported as successful.
        var secondPaymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Succeeded, markRenewalSucceeded: false);

        var exception = await ShouldDeadLetterAsync(PaymentCommand(secondPaymentId, TenantId));

        exception.Message.ShouldContain(paymentId.ToString());
        exception.Message.ShouldContain(secondPaymentId.ToString());
        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem().SettlementPaymentTransactionId.ShouldBe(paymentId);
        (await ReceiptsForPaymentAsync(secondPaymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task IssueNoInvoiceOnceCollectionEndedUnpaid()
    {
        var setup = await CreateRenewalAsync(collectionEnded: true);
        var command = new IssueSubscriptionRenewalInvoiceCommand(setup.RenewalId) { TenantId = TenantId };

        await HandleAsync(command);

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldBeEmpty();
        (await IsInInboxAsync(command)).ShouldBeTrue();
    }

    [Fact]
    public async Task IssueNoInvoiceForANonBillableRenewal()
    {
        var setup = await CreateRenewalAsync();
        await ExecuteSqlAsync($"""UPDATE payments."SubscriptionRenewals" SET "ExpectedPrice" = 0 WHERE "Id" = {setup.RenewalId}""");
        var command = new IssueSubscriptionRenewalInvoiceCommand(setup.RenewalId) { TenantId = TenantId };

        await HandleAsync(command);

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldBeEmpty();
        (await IsInInboxAsync(command)).ShouldBeTrue();
    }

    [Fact]
    public async Task IssueNoInvoiceForARenewalBeforeTheActivationBoundary()
    {
        var setup = await CreateRenewalAsync();
        await ConfigureTenantAsync(enabled: true, DateTimeOffset.UtcNow.AddMinutes(1));

        await IssueRenewalInvoiceAsync(setup.RenewalId);

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DocumentNoPaymentOfARenewalCreatedBeforeTheActivationBoundary()
    {
        var setup = await CreateRenewalAsync();
        // The payment is made after the boundary, but the obligation predates it: neither document is issued.
        await ConfigureTenantAsync(enabled: true, DateTimeOffset.UtcNow.AddSeconds(1));
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        var paymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Succeeded);
        var command = PaymentCommand(paymentId, TenantId);

        await HandleAsync(command);
        await ReconcileAsync();

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldBeEmpty();
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
        (await IsInInboxAsync(command)).ShouldBeTrue();
        (await CountOutboxAsync(".GenerateFinancialDocumentsForPaymentCommand", paymentId)).ShouldBe(0);
    }

    [Fact]
    public async Task DeadLetterAMissingRenewal()
    {
        var renewalId = Guid.CreateVersion7();

        var exception = await ShouldDeadLetterAsync(new IssueSubscriptionRenewalInvoiceCommand(renewalId) { TenantId = TenantId });

        exception.Message.ShouldContain(renewalId.ToString());
    }

    [Fact]
    public async Task DeadLetterARenewalRequestedForAnotherTenant()
    {
        var setup = await CreateRenewalAsync();

        await ShouldDeadLetterAsync(new IssueSubscriptionRenewalInvoiceCommand(setup.RenewalId) { TenantId = ForeignTenantId });

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task UseThePayerCapturedWhenTheRenewalWasCreated()
    {
        var setup = await CreateRenewalAsync();
        await ExecuteSqlAsync(
            $"""UPDATE payments."Subscriptions" SET "LastSuccessfulPaymentTransactionId" = NULL WHERE "Id" = {setup.SubscriptionId}""");

        await HandleAsync(new IssueSubscriptionRenewalInvoiceCommand(setup.RenewalId) { TenantId = TenantId });

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task VoidTheUnpaidInvoiceOnlyOnceTheObligationIsExtinguished()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        await AddRenewalAttemptAsync(setup, AttemptOutcome.Unresolved);

        // A void requested while an attempt is unresolved is stale: it completes without voiding.
        await MarkRenewalAsync(setup.RenewalId, renewal => renewal.MarkExhausted(DateTimeOffset.UtcNow));
        var early = new VoidSubscriptionRenewalInvoiceCommand(setup.RenewalId, "Renewal ended unpaid") { TenantId = TenantId };
        await HandleAsync(early);
        (await IsInInboxAsync(early)).ShouldBeTrue();
        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Issued);

        await MarkRenewalAsync(setup.RenewalId, renewal =>
            renewal.Attempts.Single().MarkFailed("declined", "Card declined", DateTimeOffset.UtcNow, null));
        await VoidRenewalInvoiceAsync(setup.RenewalId);
        await VoidRenewalInvoiceAsync(setup.RenewalId);

        var invoice = (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Void);
        invoice.VoidedBy.ShouldBe(VoidSubscriptionRenewalInvoiceHandler.RenewalWorkflowActor);
    }

    [Fact]
    public async Task CompleteAVoidWhenNoInvoiceWasEverRequired()
    {
        var setup = await CreateRenewalAsync(collectionEnded: true);
        await MarkRenewalAsync(setup.RenewalId, renewal => renewal.MarkExhausted(DateTimeOffset.UtcNow));
        var command = new VoidSubscriptionRenewalInvoiceCommand(setup.RenewalId, "Renewal ended unpaid") { TenantId = TenantId };

        await HandleAsync(command);

        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldBeEmpty();
        (await IsInInboxAsync(command)).ShouldBeTrue();
    }

    [Fact]
    public async Task DeadLetterAVoidForAMissingRenewal()
    {
        var renewalId = Guid.CreateVersion7();

        var exception = await ShouldDeadLetterAsync(
            new VoidSubscriptionRenewalInvoiceCommand(renewalId, "Renewal ended unpaid") { TenantId = TenantId });

        exception.Message.ShouldContain(renewalId.ToString());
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
    public async Task RejectStartingANewAttemptAfterInvoiceVoid()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        await MarkRenewalAsync(setup.RenewalId, renewal => renewal.MarkExhausted(DateTimeOffset.UtcNow));
        await VoidRenewalInvoiceAsync(setup.RenewalId);

        var exception = await Should.ThrowAsync<PostgresException>(() => ExecuteSqlAsync(
            $"""
            INSERT INTO payments."SubscriptionRenewalAttempts" (
                "Id", "RenewalId", "AttemptNumber", "RecurringAuthorizationId", "ProviderIdempotencyKey",
                "Status", "CreatedAtUtc", "UpdatedAtUtc", "IsDeleted")
            VALUES (gen_random_uuid(), {setup.RenewalId}, 1, {setup.AuthorizationId}, 'attempt-after-void',
                    1, now(), now(), false)
            """));

        exception.ConstraintName.ShouldBe("TR_FinancialDocuments_RenewalAttemptCollection");
        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Void);
    }

    [Fact]
    public async Task DeadLetterButPreserveVerifiedSuccessForAnExistingPaymentAfterVoid()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        var latePaymentId = await AddRenewalAttemptAsync(setup, AttemptOutcome.Failed);
        await MarkRenewalAsync(setup.RenewalId, renewal => renewal.MarkExhausted(DateTimeOffset.UtcNow));
        await VoidRenewalInvoiceAsync(setup.RenewalId);
        await ExecuteAsync(async dbContext =>
        {
            var payment = await dbContext.PaymentTransactions.SingleAsync(item => item.Id == latePaymentId);
            payment.MarkInitiated($"provider-{latePaymentId:N}", null, null, "provider accepted the earlier request");
            payment.MarkSucceeded(payment.ProviderReference, "late provider verification", DateTimeOffset.UtcNow);
            var renewal = await dbContext.SubscriptionRenewals.Include(item => item.Attempts)
                .SingleAsync(item => item.Id == setup.RenewalId);
            renewal.Attempts.Single().MarkSucceeded(DateTimeOffset.UtcNow);
            await dbContext.SaveChangesAsync();
        });

        var exception = await ShouldDeadLetterAsync(PaymentCommand(latePaymentId, TenantId));
        await ReconcileAsync();

        exception.Message.ShouldContain("manual reconciliation");
        var invoice = (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Void);
        invoice.SettlementPaymentTransactionId.ShouldBeNull();
        (await ReceiptsForPaymentAsync(latePaymentId)).ShouldBeEmpty();
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
        // Reconciliation leaves it for manual recovery instead of re-requesting it.
        (await CountOutboxAsync(".GenerateFinancialDocumentsForPaymentCommand", latePaymentId)).ShouldBe(0);
    }

    [Fact]
    public async Task RejectVoidingARenewalInvoiceWithAnUnresolvedAttemptInTheDatabase()
    {
        var setup = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(setup.RenewalId);
        await AddRenewalAttemptAsync(setup, AttemptOutcome.Unresolved);
        var invoiceId = (await InvoicesForRenewalAsync(setup.RenewalId)).Single().Id;

        var exception = await Should.ThrowAsync<PostgresException>(() => ExecuteSqlAsync(
            $"""
            UPDATE financial_documents."Invoices"
               SET "Status" = 5, "VoidedAtUtc" = now(), "LastStatusTransitionAtUtc" = now(),
                   "VoidReason" = 'bypass', "VoidedBy" = 'sql'
             WHERE "Id" = {invoiceId}
            """));

        exception.ConstraintName.ShouldBe("TR_FinancialDocuments_RenewalInvoiceVoids");
        (await InvoicesForRenewalAsync(setup.RenewalId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Issued);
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
