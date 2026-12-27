using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_DocumentingSubscriptionPurchasePayment_Should(ContainersFixture fixture)
    : FinancialDocumentWorkflowIntegrationTestBase(fixture)
{
    [Fact]
    public async Task IssueOnePaidInvoiceAndOneReceiptAcrossDuplicateCommandsEvenWhenActivationHasNotHappened()
    {
        var expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId, StakeholderAccountId, StakeholderId, expiresAtUtc: expiresAtUtc);
        var first = PaymentCommand(paymentId, TenantId);
        var duplicate = PaymentCommand(paymentId, TenantId);

        await HandleAsync(first);
        await HandleAsync(duplicate);

        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(paymentId);
        invoice.DueAtUtc!.Value.ShouldBe(expiresAtUtc, TimeSpan.FromMilliseconds(1));
        invoice.Issuer!.Name.ShouldBe(TenantIssuerName);
        invoice.TaxAmount.ShouldBe(0m);
        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        receipt.RelatedInvoiceId.ShouldBe(invoice.Id);
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
        (await CountOutboxAsync(".InvoiceIssued", invoice.Id)).ShouldBe(1);
        (await CountOutboxAsync(".ReceiptIssued", receipt.Id)).ShouldBe(1);
        (await IsInInboxAsync(first)).ShouldBeTrue();
        (await IsInInboxAsync(duplicate)).ShouldBeTrue();

        // Documents describe the paid purchase; the subscription itself was never activated here.
        var status = await QueryAsync(db => db.Subscriptions.IgnoreQueryFilters()
            .Where(item => item.BillingAccountId == StakeholderAccountId).Select(item => item.Status).SingleAsync());
        status.ShouldBe(SubscriptionStatus.Pending);
    }

    [Fact]
    public async Task KeepOriginalExpiryAsDueDateWhenProcessedAfterIt()
    {
        var expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId, StakeholderAccountId, StakeholderId,
            completedAtUtc: expiresAtUtc.AddMinutes(-5), expiresAtUtc: expiresAtUtc);

        await ProcessPaymentAsync(paymentId);

        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.DueAtUtc!.Value.ShouldBe(expiresAtUtc, TimeSpan.FromMilliseconds(1));
        invoice.IssuedAtUtc!.Value.ShouldBeGreaterThan(invoice.DueAtUtc.Value);
    }

    [Fact]
    public async Task DeadLetterAPaymentThatHasNotSucceeded()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId, succeeded: false);

        var exception = await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        exception.Message.ShouldContain(paymentId.ToString());
        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadLetterASucceededPaymentWithoutACompletionTime()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        await ExecuteSqlAsync($"""UPDATE payments."PaymentTransactions" SET "CompletedAtUtc" = NULL WHERE "Id" = {paymentId}""");

        var exception = await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        exception.Message.ShouldContain("completion timestamp");
        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadLetterAnUnsupportedPaymentIntent()
    {
        var (_, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        await ExecuteSqlAsync($"""UPDATE payments."PaymentTransactions" SET "PaymentIntent" = 99 WHERE "Id" = {paymentId}""");

        var exception = await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        exception.Message.ShouldContain("Unsupported payment intent '99'");
        exception.Message.ShouldContain(paymentId.ToString());
        exception.Message.ShouldContain(TenantId.ToString());
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadLetterAMissingPayment()
    {
        var paymentId = Guid.CreateVersion7();

        var exception = await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        exception.Message.ShouldContain(paymentId.ToString());
        exception.Message.ShouldContain(TenantId.ToString());
    }

    [Fact]
    public async Task DeadLetterAnotherTenantsPayment()
    {
        var (_, paymentId) = await CreatePurchaseAsync(ForeignTenantId, ForeignAccountId, ForeignStakeholderId);

        await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        (await QueryAsync(db => db.Invoices.IgnoreQueryFilters().CountAsync(item => item.TenantId == ForeignTenantId))).ShouldBe(0);
        (await CountReceiptsAsync(paymentId)).ShouldBe(0);
    }

    [Fact]
    public async Task DeadLetterASubscriptionPaymentWithoutAPurchaseOrRenewal()
    {
        var payment = NewSubscriptionPayment(PlanPrice);
        Succeed(payment, DateTimeOffset.UtcNow.AddMinutes(-5));
        await ExecuteAsync(async db =>
        {
            db.PaymentTransactions.Add(payment);
            await db.SaveChangesAsync();
        });

        var exception = await ShouldDeadLetterAsync(PaymentCommand(payment.Id, TenantId));

        exception.Message.ShouldContain("cannot be attributed");
        (await CountReceiptsAsync(payment.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task DeadLetterAnInitialPurchaseWithoutAnExpiryAsDueDate()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        await ExecuteSqlAsync($"""UPDATE payments."PaymentTransactions" SET "ExpiresAtUtc" = NULL WHERE "Id" = {paymentId}""");

        var exception = await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        exception.Message.ShouldContain("no expiry");
        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadLetterWhenTheRecipientCannotBeResolved()
    {
        // A billing account edited outside the aggregate cannot produce a valid recipient snapshot.
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        await ExecuteSqlAsync($"""UPDATE payments."BillingAccounts" SET "DisplayName" = ' ' WHERE "Id" = {StakeholderAccountId}""");

        var exception = await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        exception.Message.ShouldContain(StakeholderAccountId.ToString());
        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task IssueNothingForPaymentsBeforeTheActivationBoundary()
    {
        await ConfigureTenantAsync(enabled: true, DateTimeOffset.UtcNow.AddDays(1));
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var command = PaymentCommand(paymentId, TenantId);

        await HandleAsync(command);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
        (await IsInInboxAsync(command)).ShouldBeTrue();
    }

    [Fact]
    public async Task NotFallBackToProjectProfileWhenTenantExplicitlyDisabled()
    {
        await ConfigureTenantAsync(enabled: false, ActivationBoundaryUtc);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var command = PaymentCommand(paymentId, TenantId);

        await HandleAsync(command);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
        (await IsInInboxAsync(command)).ShouldBeTrue();
    }

    [Fact]
    public async Task UseTheProjectIssuerWhenTheTenantHasNoSettings()
    {
        await RemoveTenantSettingsAsync();
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var command = PaymentCommand(paymentId, TenantId);

        await HandleAsync(command);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem().Issuer!.Name.ShouldBe(ProjectIssuerName);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem().Issuer.Name.ShouldBe(ProjectIssuerName);
        (await IsInInboxAsync(command)).ShouldBeTrue();
    }

    [Fact]
    public async Task DeadLetterInvalidConfigurationAndDocumentWhenTheSameMessageIsReplayedAfterRemediation()
    {
        await ConfigureTenantAsync(enabled: true, ActivationBoundaryUtc, explicitNoTaxApproved: false);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var command = PaymentCommand(paymentId, TenantId);

        var exception = await ShouldDeadLetterAsync(command);
        exception.Message.ShouldContain("tax policy");
        (await InvoicesForPurchaseAsync(purchaseId)).ShouldBeEmpty();

        await ConfigureTenantAsync(enabled: true, ActivationBoundaryUtc);
        await HandleAsync(command);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Paid);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        (await IsInInboxAsync(command)).ShouldBeTrue();
    }

    [Fact]
    public async Task NotRewriteIssuedDocumentsAfterIssuerConfigurationChanges()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        await ProcessPaymentAsync(paymentId);
        var original = (await ReceiptsForPaymentAsync(paymentId)).Single();

        await ConfigureTenantAsync(enabled: true, ActivationBoundaryUtc, "Renamed Issuer Ltd");
        await ProcessPaymentAsync(paymentId);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem().Issuer!.Name.ShouldBe(TenantIssuerName);
        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        receipt.Issuer.Name.ShouldBe(TenantIssuerName);
        receipt.PublicNumber.ShouldBe(original.PublicNumber);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
    }

    [Fact]
    public async Task SettleLaterInvoiceWithoutReissuingAnEarlierReceipt()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var earlier = (await IssueReceiptAsync(paymentId, issuerName: "Earlier Issuer")).ShouldNotBeNull();

        await ProcessPaymentAsync(paymentId);
        await ProcessPaymentAsync(paymentId);

        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(paymentId);
        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        receipt.Id.ShouldBe(earlier.ReceiptId);
        receipt.Issuer.Name.ShouldBe("Earlier Issuer");
        // The receipt is immutable: it keeps no invoice link, and the payment and purchase relate the two documents.
        receipt.RelatedInvoiceId.ShouldBeNull();
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
    }

    [Fact]
    public async Task IssueAnInterruptedDraftInsteadOfCreatingAnotherInvoice()
    {
        var expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId, StakeholderAccountId, StakeholderId, expiresAtUtc: expiresAtUtc);
        var draftId = await CreateSubscriptionDraftAsync(purchaseId);

        await ProcessPaymentAsync(paymentId);

        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        invoice.Id.ShouldBe(draftId);
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(paymentId);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem().RelatedInvoiceId.ShouldBe(draftId);
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
    }

    [Fact]
    public async Task SettleAnIssuedButUnsettledInvoiceOnReplay()
    {
        var expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId, StakeholderAccountId, StakeholderId, expiresAtUtc: expiresAtUtc);
        var draftId = await CreateSubscriptionDraftAsync(purchaseId);
        await IssueDraftAsync(draftId, expiresAtUtc);

        await ProcessPaymentAsync(paymentId);

        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.SettlementPaymentTransactionId.ShouldBe(paymentId);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem().RelatedInvoiceId.ShouldBe(draftId);
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
    }

    [Fact]
    public async Task IssueTheMissingReceiptWhenTheInvoiceWasAlreadySettled()
    {
        var expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30);
        var (purchaseId, paymentId) = await CreatePurchaseAsync(
            TenantId, StakeholderAccountId, StakeholderId, expiresAtUtc: expiresAtUtc);
        var draftId = await CreateSubscriptionDraftAsync(purchaseId);
        await IssueDraftAsync(draftId, expiresAtUtc, paymentId);

        await ProcessPaymentAsync(paymentId);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Paid);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem().RelatedInvoiceId.ShouldBe(draftId);
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
    }

    [Fact]
    public async Task DeadLetterASuccessfulPaymentAgainstAVoidedInvoice()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);
        var draftId = await CreateSubscriptionDraftAsync(purchaseId);
        await VoidInvoiceAsync(draftId);

        var exception = await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        exception.Message.ShouldContain("manual reconciliation");
        var invoice = (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Void);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ConvergeOnOneDocumentSetUnderConcurrentProcessing()
    {
        var (purchaseId, paymentId) = await CreatePurchaseAsync(TenantId, StakeholderAccountId, StakeholderId);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            try
            {
                await ProcessPaymentAsync(paymentId);
                return (Exception?)null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }));

        // A losing worker may only fail with a retryable conflict; it must never be dead-lettered.
        outcomes.ShouldContain(outcome => outcome == null);
        outcomes.ShouldAllBe(outcome =>
            outcome == null || !(outcome is Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions.CannotProcessMessageNonTransientException));
        await ProcessPaymentAsync(paymentId);

        (await InvoicesForPurchaseAsync(purchaseId)).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Paid);
        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        (await LastAllocatedAsync(FinancialDocumentType.Invoice)).ShouldBe(1);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
    }
}
