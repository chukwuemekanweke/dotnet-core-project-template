using BackendProjectTemplate.Application.FinancialDocuments.Workflows;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

/// <summary>
/// Drives <see cref="FinancialDocumentWorkflowService"/> against the real schema: tenant issuer settings are enabled
/// from a fixed activation boundary, and renewals are built with real subscriptions, periods, recurring
/// authorizations and attempts so the workflow integrity triggers see the same rows production writes.
/// </summary>
public abstract class FinancialDocumentWorkflowIntegrationTestBase(ContainersFixture fixture)
    : FinancialDocumentIntegrationTestBase(fixture)
{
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

    protected async Task ProcessPaymentAsync(Guid paymentId)
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<FinancialDocumentWorkflowService>()
            .ProcessPaymentAsync(TenantId, paymentId, CancellationToken.None);
    }

    protected async Task IssueRenewalInvoiceAsync(Guid renewalId)
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<FinancialDocumentWorkflowService>()
            .IssueRenewalInvoiceAsync(TenantId, renewalId, CancellationToken.None);
    }

    protected async Task VoidRenewalInvoiceAsync(Guid renewalId)
    {
        using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<FinancialDocumentWorkflowService>()
            .VoidRenewalInvoiceAsync(TenantId, renewalId, "Renewal ended unpaid", CancellationToken.None);
    }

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
        var renewal = SubscriptionRenewal.Create(subscription, period, period.PeriodEndUtc.AddDays(-3), TimeSpan.FromDays(7));
        dbContext.AddRange(subscription, initialPayment, purchase, authorization, renewal);
        await dbContext.SaveChangesAsync();
        return new RenewalSetup(renewal.Id, authorization.Id, renewal.CollectionDeadlineUtc!.Value, renewal.ExpectedPrice);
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

    private PaymentTransaction NewSubscriptionPayment(decimal amount) =>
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

    protected sealed record RenewalSetup(Guid RenewalId, Guid AuthorizationId, DateTimeOffset CollectionDeadlineUtc, decimal Price);
}
