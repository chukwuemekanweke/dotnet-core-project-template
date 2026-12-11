using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.Payments.Entities;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

[Collection(nameof(ContainersCollection))]
public sealed class When_DocumentingWalletFunding_Should(ContainersFixture fixture)
    : FinancialDocumentWorkflowIntegrationTestBase(fixture)
{
    [Fact]
    public async Task IssueOneReceiptAndNoInvoiceAfterTheCreditCommits()
    {
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);

        await ProcessPaymentAsync(paymentId);
        await ProcessPaymentAsync(paymentId);

        var receipt = (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        receipt.BillingAccountId.ShouldBe(StakeholderAccountId);
        receipt.RelatedInvoiceId.ShouldBeNull();
        receipt.Issuer.Name.ShouldBe(TenantIssuerName);
        (await CountInvoicesAsync()).ShouldBe(0);
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
        (await CountOutboxAsync(".ReceiptIssued", receipt.Id)).ShouldBe(1);
    }

    [Fact]
    public async Task ConvergeOnOneReceiptUnderConcurrentProcessing()
    {
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);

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
        outcomes.ShouldContain(outcome => outcome == null);
        outcomes.ShouldAllBe(outcome =>
            outcome == null || !(outcome is Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions.CannotProcessMessageNonTransientException));
        await ProcessPaymentAsync(paymentId);

        (await ReceiptsForPaymentAsync(paymentId)).ShouldHaveSingleItem();
        (await LastAllocatedAsync(FinancialDocumentType.Receipt)).ShouldBe(1);
    }

    [Fact]
    public async Task DeadLetterAWalletPaymentWithoutItsCredit()
    {
        var paymentId = await CreateUncreditedTopUpAsync(PaymentStatus.Succeeded);

        var exception = await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        exception.Message.ShouldContain("no committed wallet credit");
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadLetterAWalletPaymentWhoseCreditDoesNotMatch()
    {
        var paymentId = await CreateWalletTopUpAsync(TenantId, StakeholderId);
        await ExecuteSqlAsync($"""UPDATE payments."WalletTransactions" SET "Amount" = 1 WHERE "PaymentTransactionId" = {paymentId}""");

        var exception = await ShouldDeadLetterAsync(PaymentCommand(paymentId, TenantId));

        exception.Message.ShouldContain("not an exact wallet-funding credit");
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadLetterAWalletPaymentWithoutAStakeholderBillingAccount()
    {
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"),
            PaymentIntent.WalletTopUp,
            Guid.CreateVersion7(),
            5_000m,
            NairaId,
            CountryId,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            TenantId);
        Succeed(payment, DateTimeOffset.UtcNow.AddMinutes(-5));
        await ExecuteAsync(async db =>
        {
            db.PaymentTransactions.Add(payment);
            await db.SaveChangesAsync();
        });

        var exception = await ShouldDeadLetterAsync(PaymentCommand(payment.Id, TenantId));

        exception.Message.ShouldContain("no stakeholder billing account");
        (await ReceiptsForPaymentAsync(payment.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task IssueNothingForUnderpaidTopUps()
    {
        var paymentId = await CreateUncreditedTopUpAsync(PaymentStatus.Underpaid);
        var command = PaymentCommand(paymentId, TenantId);

        await HandleAsync(command);

        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
        (await CountTenantReceiptsAsync()).ShouldBe(0);
        (await IsInInboxAsync(command)).ShouldBeTrue();
    }

    [Fact]
    public async Task RejectAWalletReceiptWithoutCreditInTheDatabase()
    {
        var paymentId = await CreateUncreditedTopUpAsync(PaymentStatus.Succeeded);

        var exception = await Should.ThrowAsync<FinancialDocumentImmutabilityException>(() => ExecuteAsync(async db =>
        {
            var payment = await db.PaymentTransactions.AsNoTracking().SingleAsync(item => item.Id == paymentId);
            var account = await db.BillingAccounts.AsNoTracking().SingleAsync(item => item.Id == StakeholderAccountId);
            var currency = await db.Currencies.AsNoTracking().SingleAsync(item => item.Id == payment.CurrencyId);
            var evidence = VerifiedSettlementEvidence.FromSucceededPayment(
                payment, FinancialDocumentCurrency.FromReferenceData(currency), account, null);
            db.Receipts.Add(Receipt.IssueForVerifiedPayment(
                evidence, "2026", 1, DateTimeOffset.UtcNow, Party("Issuer"), Party("Recipient"),
                ReceiptIssuancePurpose.OriginalVerifiedPayment, null));
            await db.SaveChangesAsync();
        }));

        exception.InnerException.ShouldBeOfType<DbUpdateException>().InnerException.ShouldBeOfType<Npgsql.PostgresException>();
        (await ReceiptsForPaymentAsync(paymentId)).ShouldBeEmpty();
    }

    private async Task<Guid> CreateUncreditedTopUpAsync(PaymentStatus status)
    {
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"),
            PaymentIntent.WalletTopUp,
            Guid.CreateVersion7(),
            5_000m,
            NairaId,
            CountryId,
            Guid.CreateVersion7(),
            StakeholderId,
            TenantId);
        var completedAtUtc = DateTimeOffset.UtcNow.AddMinutes(-5);
        if (status == PaymentStatus.Succeeded)
        {
            Succeed(payment, completedAtUtc);
        }
        else
        {
            payment.MarkInitiated($"provider-{payment.Id:N}", null, completedAtUtc.AddHours(1), null);
            payment.MarkUnderpaid(payment.ProviderReference, 4_000m, "underpaid", completedAtUtc);
        }

        await ExecuteAsync(async db =>
        {
            db.PaymentTransactions.Add(payment);
            await db.SaveChangesAsync();
        });
        return payment.Id;
    }
}
