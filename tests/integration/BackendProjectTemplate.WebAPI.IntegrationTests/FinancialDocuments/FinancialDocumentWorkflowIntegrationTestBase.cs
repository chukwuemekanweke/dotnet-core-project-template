extern alias consumer;

using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ReconcileFinancialDocuments;
using BackendProjectTemplate.Application.FinancialDocuments.Sources;
using BackendProjectTemplate.Contracts.Commands;
using BackendProjectTemplate.Contracts.Commands.FinancialDocuments;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Infrastructure.Persistence;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using consumer::BackendProjectTemplate.Consumer.FinancialDocuments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

/// <summary>
/// Drives the real document consumer handlers (including the message inbox) against the real schema: tenant issuer
/// settings are enabled from a fixed activation boundary, and renewals are built with real subscriptions, periods,
/// recurring authorizations and attempts so the workflow integrity triggers see the same rows production writes.
/// </summary>
public abstract class FinancialDocumentWorkflowIntegrationTestBase(ContainersFixture fixture)
    : FinancialDocumentIntegrationTestBase(fixture)
{
    protected const string ProjectIssuerName = "BackendProjectTemplate Integration Tests";
    protected const string TenantIssuerName = "Tenant Issuer Ltd";

    protected DateTimeOffset ActivationBoundaryUtc { get; } = DateTimeOffset.UtcNow.AddDays(-60);

    public enum AttemptOutcome
    {
        Succeeded,
        Failed,
        Unresolved
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await ConfigureTenantAsync(enabled: true, ActivationBoundaryUtc, TenantIssuerName);
    }

    protected async Task ConfigureTenantAsync(
        bool enabled,
        DateTimeOffset activationBoundaryUtc,
        string issuerName = TenantIssuerName,
        bool explicitNoTaxApproved = true)
    {
        await RemoveTenantSettingsAsync();
        await ExecuteAsync(async dbContext =>
        {
            dbContext.TenantFinancialDocumentSettings.Add(TenantFinancialDocumentSettings.Create(
                TenantId,
                enabled,
                activationBoundaryUtc,
                DocumentPartySnapshot.Create(issuerName, "NG"),
                explicitNoTaxApproved));
            await dbContext.SaveChangesAsync();
        });
    }

    protected Task RemoveTenantSettingsAsync() =>
        ExecuteAsync(dbContext => dbContext.TenantFinancialDocumentSettings.IgnoreQueryFilters()
            .Where(item => item.TenantId == TenantId)
            .ExecuteDeleteAsync());

    protected static GenerateFinancialDocumentsForPaymentCommand PaymentCommand(Guid paymentId, Guid tenantId) =>
        new(paymentId) { TenantId = tenantId };

    protected Task ProcessPaymentAsync(Guid paymentId) => HandleAsync(PaymentCommand(paymentId, TenantId));

    protected Task IssueRenewalInvoiceAsync(Guid renewalId) =>
        HandleAsync(new IssueSubscriptionRenewalInvoiceCommand(renewalId) { TenantId = TenantId });

    protected Task VoidRenewalInvoiceAsync(Guid renewalId) =>
        HandleAsync(new VoidSubscriptionRenewalInvoiceCommand(renewalId, "Renewal ended unpaid") { TenantId = TenantId });

    /// <summary>
    /// Runs the command through its consumer handler exactly as the broker would deliver it, inbox included. Handler
    /// collaborators that only the Consumer host registers are composed here from the WebAPI host's services.
    /// </summary>
    protected async Task HandleAsync(BaseCommand command)
    {
        using var scope = CreateScope();
        var services = scope.ServiceProvider;
        var messageContext = new TestMessageContext();
        var draftIssuer = ActivatorUtilities.CreateInstance<InvoiceDraftIssuer>(services);
        var renewalIssuer = ActivatorUtilities.CreateInstance<SubscriptionRenewalInvoiceIssuer>(services, draftIssuer);
        switch (command)
        {
            case GenerateFinancialDocumentsForPaymentCommand payment:
                await ActivatorUtilities
                    .CreateInstance<GenerateFinancialDocumentsForPaymentHandler>(services, messageContext, draftIssuer, renewalIssuer)
                    .HandleAsync(payment, CancellationToken.None);
                break;
            case IssueSubscriptionRenewalInvoiceCommand issue:
                await ActivatorUtilities
                    .CreateInstance<IssueSubscriptionRenewalInvoiceHandler>(services, messageContext, renewalIssuer)
                    .HandleAsync(issue, CancellationToken.None);
                break;
            case VoidSubscriptionRenewalInvoiceCommand @void:
                await ActivatorUtilities
                    .CreateInstance<VoidSubscriptionRenewalInvoiceHandler>(services, messageContext)
                    .HandleAsync(@void, CancellationToken.None);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(command), command.GetType().Name, "Not a financial-document command.");
        }
    }

    /// <summary>
    /// Asserts the command is dead-lettered (non-transient) and was not recorded as handled, so a replay after
    /// remediation is still processed.
    /// </summary>
    protected async Task<CannotProcessMessageNonTransientException> ShouldDeadLetterAsync(BaseCommand command)
    {
        var exception = await Should.ThrowAsync<CannotProcessMessageNonTransientException>(() => HandleAsync(command));
        (await IsInInboxAsync(command)).ShouldBeFalse();
        return exception;
    }

    protected Task<bool> IsInInboxAsync(BaseCommand command) =>
        QueryAsync(dbContext => dbContext.MessageInboxes.AnyAsync(item => item.MessageId == command.MessageId));

    protected async Task ReconcileAsync(
        int maxRequests = 5,
        TimeSpan? recheckDelay = null,
        int batchSize = 500)
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<FinancialDocumentReconciliationService>().HandleAsync(
            new FinancialDocumentReconciliationPolicy(
                TimeSpan.FromDays(1),
                TimeSpan.Zero,
                recheckDelay ?? TimeSpan.Zero,
                maxRequests,
                batchSize),
            CancellationToken.None);
    }

    protected Task<Guid> CreateRenewalDraftAsync(Guid renewalId) =>
        CreateDraftAsync(
            new InvoiceSourceRequest(
                TenantId,
                StakeholderAccountId,
                NairaId,
                FinancialDocumentSourceType.SubscriptionRenewal,
                null,
                null,
                renewalId),
            PlanPrice);

    /// <summary>Issues a draft through the application handler, optionally settling it in the same transaction.</summary>
    protected async Task IssueDraftAsync(Guid invoiceId, DateTimeOffset dueAtUtc, Guid? settlementPaymentId = null)
    {
        using var scope = CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IssueInvoiceHandler>().HandleAsync(
            new IssueInvoiceCommand(TenantId, invoiceId, dueAtUtc, SettlementPaymentTransactionId: settlementPaymentId),
            CancellationToken.None)).ShouldNotBeNull();
    }

    protected Task VoidInvoiceAsync(Guid invoiceId) =>
        ExecuteAsync(async dbContext =>
        {
            var invoice = await dbContext.Invoices.Include(item => item.Lines).SingleAsync(item => item.Id == invoiceId);
            invoice.Void("Voided by an operator", "test:operator", DateTimeOffset.UtcNow);
            await dbContext.SaveChangesAsync();
        });

    protected Task ExecuteSqlAsync(FormattableString sql) =>
        ExecuteAsync(dbContext => dbContext.Database.ExecuteSqlInterpolatedAsync(sql));

    protected Task<List<Invoice>> InvoicesForPurchaseAsync(Guid purchaseId) =>
        QueryAsync(dbContext => dbContext.Invoices.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.SubscriptionPurchaseId == purchaseId)
            .ToListAsync());

    protected Task<List<Invoice>> InvoicesForRenewalAsync(Guid renewalId) =>
        QueryAsync(dbContext => dbContext.Invoices.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.SubscriptionRenewalId == renewalId)
            .ToListAsync());

    protected Task<List<Receipt>> ReceiptsForPaymentAsync(Guid paymentId) =>
        QueryAsync(dbContext => dbContext.Receipts.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.PaymentTransactionId == paymentId)
            .ToListAsync());

    protected Task<int> CountInvoicesAsync() =>
        QueryAsync(dbContext => dbContext.Invoices.IgnoreQueryFilters().CountAsync(item => item.TenantId == TenantId));

    protected Task<int> CountTenantReceiptsAsync() =>
        QueryAsync(dbContext => dbContext.Receipts.IgnoreQueryFilters().CountAsync(item => item.TenantId == TenantId));

    protected Task<int> CountOutboxAsync(string typeSuffix, Guid documentSourceId) =>
        QueryAsync(dbContext =>
        {
            var sourceText = documentSourceId.ToString();
            return dbContext.OutboxMessages.CountAsync(item =>
                item.Type.EndsWith(typeSuffix) && item.Payload.Contains(sourceText));
        });

    /// <summary>
    /// Creates an active auto-renewing subscription paid by an initial purchase, and the renewal obligation for its
    /// next period. With <paramref name="collectionEnded"/> the renewal's grace period is already over.
    /// </summary>
    protected async Task<RenewalSetup> CreateRenewalAsync(bool collectionEnded = false)
    {
        using var scope = CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var plan = await dbContext.SubscriptionPlans.SingleAsync(item => item.Id == PlanId);
        var now = DateTimeOffset.UtcNow;
        var activatedAtUtc = collectionEnded ? now.AddMonths(-1).AddDays(-10) : now.AddMonths(-1).AddHours(1);
        var subscription = Subscription.CreatePending(
            TenantId, StakeholderAccountId, plan.Id, BillingInterval.Monthly, true, activatedAtUtc.AddMinutes(-1),
            Guid.CreateVersion7(), StakeholderId.ToString());
        var initialPayment = NewSubscriptionPayment(plan.GetPrice(BillingInterval.Monthly));
        Succeed(initialPayment, activatedAtUtc.AddMinutes(-1));
        var purchase = SubscriptionPurchase.Create(
            TenantId, StakeholderAccountId, subscription.Id, plan, BillingInterval.Monthly, initialPayment.Id, StakeholderId);
        var period = subscription.ActivateFromPayment(purchase, initialPayment.Id, activatedAtUtc, Guid.CreateVersion7());
        purchase.MarkFulfilled(activatedAtUtc);
        var authorization = RecurringPaymentAuthorization.Create(
            TenantId,
            StakeholderAccountId,
            PaymentProviderId,
            $"customer-{Guid.CreateVersion7():N}",
            plan.CurrencyId,
            initialPayment.Id,
            activatedAtUtc,
            activatedAtUtc);
        var renewal = SubscriptionRenewal.Create(
            subscription,
            period,
            StakeholderId,
            period.PeriodEndUtc.AddDays(-3),
            TimeSpan.FromDays(7));
        dbContext.AddRange(subscription, initialPayment, purchase, authorization, renewal);
        await dbContext.SaveChangesAsync();
        return new RenewalSetup(
            renewal.Id,
            subscription.Id,
            authorization.Id,
            renewal.CollectionDeadlineUtc!.Value,
            renewal.ExpectedPrice);
    }

    /// <summary>Starts a renewal attempt with its own payment and records its outcome on both records.</summary>
    protected async Task<Guid> AddRenewalAttemptAsync(RenewalSetup setup, AttemptOutcome outcome, bool markRenewalSucceeded = true)
    {
        using var scope = CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var renewal = await dbContext.SubscriptionRenewals.Include(item => item.Attempts).SingleAsync(item => item.Id == setup.RenewalId);
        var now = DateTimeOffset.UtcNow;
        var payment = NewSubscriptionPayment(setup.Price);
        var attempt = renewal.StartAttempt(
            setup.AuthorizationId, payment.Id, $"renewal-{renewal.Id}-{renewal.Attempts.Count + 1}", now.AddMinutes(-10));
        switch (outcome)
        {
            case AttemptOutcome.Succeeded:
                payment.MarkInitiated($"provider-{payment.Id:N}", null, now.AddHours(1), null);
                payment.MarkSucceeded(payment.ProviderReference, "verified", now.AddMinutes(-5));
                if (markRenewalSucceeded)
                {
                    attempt.MarkSucceeded(now.AddMinutes(-5));
                }

                break;
            case AttemptOutcome.Failed:
                attempt.MarkFailed("declined", "Card declined", now.AddMinutes(-5), null);
                renewal.MarkRetryScheduled(now.AddDays(1));
                break;
            case AttemptOutcome.Unresolved:
                attempt.MarkUnknown("Provider timeout");
                break;
        }

        dbContext.PaymentTransactions.Add(payment);
        await dbContext.SaveChangesAsync();
        return payment.Id;
    }

    protected Task MarkRenewalAsync(Guid renewalId, Action<SubscriptionRenewal> change) =>
        ExecuteAsync(async dbContext =>
        {
            var renewal = await dbContext.SubscriptionRenewals.Include(item => item.Attempts).SingleAsync(item => item.Id == renewalId);
            change(renewal);
            await dbContext.SaveChangesAsync();
        });

    protected PaymentTransaction NewSubscriptionPayment(decimal amount) =>
        PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"),
            PaymentIntent.Subscription,
            Guid.CreateVersion7(),
            amount,
            NairaId,
            CountryId,
            Guid.CreateVersion7(),
            StakeholderId,
            TenantId);

    protected sealed record RenewalSetup(
        Guid RenewalId,
        Guid SubscriptionId,
        Guid AuthorizationId,
        DateTimeOffset CollectionDeadlineUtc,
        decimal Price);

    private sealed class TestMessageContext : IMessageContext
    {
        public IReadOnlyDictionary<string, object?> Headers { get; } = new Dictionary<string, object?>();
        public string? MessageType => null;
        public Guid? MessageId => null;
        public string? CorrelationId { get; } = Guid.CreateVersion7().ToString("N");
        public string? CausationId => null;
        public string? ParentOperationId => null;

        public string? GetHeader(string key) => null;
    }
}
