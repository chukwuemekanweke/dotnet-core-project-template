using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Sources;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.ReferenceData.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Infrastructure.Persistence;
using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments;

/// <summary>
/// Seeds two tenants with real stakeholders, billing accounts, a supported currency pair and a subscription
/// plan, so financial-document tests run against the real schema, foreign keys, check constraints and
/// integrity triggers. Cleanup runs with <c>session_replication_role = replica</c>: the privileged maintenance
/// path the integrity triggers intentionally do not cover.
/// </summary>
public abstract class FinancialDocumentIntegrationTestBase(ContainersFixture fixture)
    : WebApiIntegrationTestBase(fixture), IAsyncLifetime
{
    protected const decimal PlanPrice = 12_500.00m;
    private const string Password = "P@ssw0rd123!";

    private readonly List<Guid> _userIds = [];
    private readonly Dictionary<Guid, string> _emails = [];
    private readonly List<Guid> _createdCurrencyIds = [];
    private readonly List<Guid> _stakeholderTypeIds = [];
    private readonly List<Guid> _additionalPlanIds = [];
    private readonly string _planCode = $"FD{Guid.CreateVersion7():N}"[..20].ToUpperInvariant();
    private Guid _countryId;
    private Guid _planId;
    private Guid _providerId;

    protected Guid TenantId { get; } = Guid.CreateVersion7();
    protected Guid ForeignTenantId { get; } = Guid.CreateVersion7();
    protected Guid StakeholderId { get; private set; }
    protected Guid OtherStakeholderId { get; private set; }
    protected Guid ForeignStakeholderId { get; private set; }

    /// <summary>A stakeholder in the foreign tenant with no billing account, for signing in as an administrator.</summary>
    protected Guid AdminStakeholderId { get; private set; }

    protected Guid AdminUserId { get; private set; }
    protected Guid StakeholderAccountId { get; private set; }
    protected Guid OtherStakeholderAccountId { get; private set; }
    protected Guid TenantAccountId { get; private set; }
    protected Guid ForeignAccountId { get; private set; }
    protected Guid NairaId { get; private set; }
    protected Guid DollarId { get; private set; }
    protected Guid PlanId => _planId;
    protected Guid CountryId => _countryId;
    protected Guid PaymentProviderId => _providerId;

    public virtual async Task InitializeAsync()
    {
        await InitializeClientAsync();
        await SeedAsync();
    }

    public virtual async Task DisposeAsync()
    {
        await CleanupAsync();
        await DisposeClientAsync();
    }

    /// <summary>The verified sign-in email of a seeded stakeholder; every seeded user shares one password.</summary>
    protected string EmailOf(Guid stakeholderId) => _emails[stakeholderId];

    protected static string SeededPassword => Password;

    protected static DocumentPartySnapshot Party(string name) => DocumentPartySnapshot.Create(name, "NG");

    protected async Task<(Guid PurchaseId, Guid PaymentId)> CreatePurchaseAsync(
        Guid tenantId,
        Guid accountId,
        Guid stakeholderId,
        bool succeeded = true,
        DateTimeOffset? completedAtUtc = null,
        DateTimeOffset? expiresAtUtc = null,
        SubscriptionPlan? additionalPlan = null)
    {
        using var scope = CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var plan = additionalPlan ?? await dbContext.SubscriptionPlans.SingleAsync(item => item.Id == _planId);
        if (additionalPlan is not null)
        {
            dbContext.SubscriptionPlans.Add(additionalPlan);
            _additionalPlanIds.Add(additionalPlan.Id);
        }
        var now = DateTimeOffset.UtcNow;
        var subscription = Subscription.CreatePending(
            tenantId, accountId, plan.Id, BillingInterval.Monthly, false, now, Guid.CreateVersion7(), null);
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"),
            PaymentIntent.Subscription,
            Guid.CreateVersion7(),
            plan.GetPrice(BillingInterval.Monthly),
            plan.CurrencyId,
            _countryId,
            Guid.CreateVersion7(),
            stakeholderId,
            tenantId);
        var purchase = SubscriptionPurchase.Create(
            tenantId, accountId, subscription.Id, plan, BillingInterval.Monthly, payment.Id, stakeholderId);
        if (succeeded)
        {
            Succeed(payment, completedAtUtc ?? now.AddMinutes(-5), expiresAtUtc);
        }

        dbContext.AddRange(subscription, payment, purchase);
        await dbContext.SaveChangesAsync();
        return (purchase.Id, payment.Id);
    }

    protected async Task<Guid> CreateWalletTopUpAsync(
        Guid tenantId,
        Guid stakeholderId,
        decimal amount = 50.00m,
        Guid? currencyId = null)
    {
        using var scope = CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var payment = PaymentTransaction.Create(
            Guid.CreateVersion7().ToString("N"),
            PaymentIntent.WalletTopUp,
            Guid.CreateVersion7(),
            amount,
            currencyId ?? NairaId,
            _countryId,
            Guid.CreateVersion7(),
            stakeholderId,
            tenantId);
        Succeed(payment, DateTimeOffset.UtcNow.AddMinutes(-5));
        var resolvedCurrencyId = currencyId ?? NairaId;
        var wallet = await dbContext.Wallets.SingleOrDefaultAsync(item =>
            item.StakeholderId == stakeholderId && item.CurrencyId == resolvedCurrencyId);
        if (wallet is null)
        {
            wallet = Wallet.Create(stakeholderId, tenantId, resolvedCurrencyId);
            dbContext.Wallets.Add(wallet);
        }

        wallet.Credit(amount);
        var credit = WalletTransaction.CreateCredit(
            wallet.Id,
            payment.Id,
            payment.MerchantReference,
            amount,
            resolvedCurrencyId,
            WalletTransactionCategory.WalletFunding,
            "Wallet funding",
            "Verified wallet funding credit");
        dbContext.AddRange(payment, credit);
        await dbContext.SaveChangesAsync();
        return payment.Id;
    }

    protected Task<Guid> CreateSubscriptionDraftAsync(Guid purchaseId, decimal? unitAmount = null) =>
        CreateDraftAsync(
            new InvoiceSourceRequest(
                TenantId, StakeholderAccountId, NairaId, FinancialDocumentSourceType.SubscriptionPurchase, purchaseId, null),
            unitAmount ?? PlanPrice);

    protected async Task<IssueInvoiceResult> IssueInvoiceAsync(Guid invoiceId)
    {
        using var scope = CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<IssueInvoiceHandler>();
        var result = await handler.HandleAsync(new IssueInvoiceCommand(TenantId, invoiceId), CancellationToken.None);
        return result.ShouldNotBeNull();
    }

    protected async Task<IssueReceiptResult?> IssueReceiptAsync(
        Guid paymentId,
        Guid? accountId = null,
        string issuerName = "Issuer",
        ReceiptIssuancePurpose purpose = ReceiptIssuancePurpose.OriginalVerifiedPayment,
        Guid? tenantId = null)
    {
        using var scope = CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<IssueReceiptHandler>();
        return await handler.HandleAsync(
            new IssueReceiptCommand(
                tenantId ?? TenantId,
                accountId ?? StakeholderAccountId,
                paymentId,
                Party(issuerName),
                Party("Recipient"),
                purpose),
            CancellationToken.None);
    }

    protected async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected async Task ExecuteAsync(Func<AppDbContext, Task> action)
    {
        using var scope = CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected Task<long> LastAllocatedAsync(FinancialDocumentType documentType) =>
        QueryAsync(dbContext => dbContext.FinancialDocumentNumberSequences
            .Where(item => item.TenantId == TenantId && item.DocumentType == documentType)
            .Select(item => item.LastAllocatedValue)
            .SingleOrDefaultAsync());

    protected Task<int> CountReceiptsAsync(Guid paymentId) =>
        QueryAsync(dbContext => dbContext.Receipts.IgnoreQueryFilters().CountAsync(item => item.PaymentTransactionId == paymentId));

    protected async Task<Guid> CreateDraftAsync(InvoiceSourceRequest request, decimal unitAmount)
    {
        using var scope = CreateScope();
        var verification = await scope.ServiceProvider.GetRequiredService<InvoiceSourceVerifier>()
            .VerifyAsync(request, CancellationToken.None);
        verification.Succeeded.ShouldBeTrue(verification.FailureDetail ?? verification.Failure?.ToString());
        var invoice = Invoice.CreateDraft(verification.Attribution!, verification.Currency!);
        invoice.SetParties(Party("Issuer"), Party("Recipient"));
        invoice.AddLine("Subscription", 1, unitAmount, 0, TaxSnapshot.NoTax());
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        dbContext.Invoices.Add(invoice);
        await dbContext.SaveChangesAsync();
        return invoice.Id;
    }

    protected static void Succeed(PaymentTransaction payment, DateTimeOffset completedAtUtc, DateTimeOffset? expiresAtUtc = null)
    {
        payment.MarkInitiated($"provider-{payment.Id:N}", null, expiresAtUtc ?? completedAtUtc.AddHours(1), null);
        payment.MarkSucceeded(payment.ProviderReference, "verified", completedAtUtc);
    }

    private async Task SeedAsync()
    {
        using var scope = CreateScope();
        var identityService = scope.ServiceProvider.GetRequiredService<IAuthenticationIdentityService>();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        NairaId = await ResolveCurrencyAsync(dbContext, "NGN", "Naira");
        DollarId = await ResolveCurrencyAsync(dbContext, "USD", "US Dollar");

        // A user-assigned ISO 3166 alpha-2 code: valid for document party snapshots and never seeded as a real country.
        var usedCodes = await dbContext.Countries.IgnoreQueryFilters().Select(item => item.ShortCode).ToListAsync();
        var countryCode = Enumerable.Range('A', 26).Select(letter => $"X{(char)letter}")
            .Concat(Enumerable.Range('M', 14).Select(letter => $"Q{(char)letter}"))
            .First(code => !usedCodes.Contains(code));
        var country = Country.Create("Financial Documents Country", countryCode, "+999", "https://example.com/fd.svg");
        dbContext.Countries.Add(country);
        _countryId = country.Id;
        var stakeholderIds = new List<Guid>();
        var userIds = new List<Guid>();
        foreach (var tenantId in new[] { TenantId, TenantId, ForeignTenantId, ForeignTenantId })
        {
            if (!await dbContext.Tenants.IgnoreQueryFilters().AnyAsync(item => item.Id == tenantId)
                && !dbContext.Tenants.Local.Any(item => item.Id == tenantId))
            {
                dbContext.Tenants.Add(Tenant.Create(tenantId, $"Tenant {tenantId:N}"[..20], $"fin-docs-{tenantId:N}"));
                var type = StakeholderType.Create(tenantId, "Customer", "customer");
                _stakeholderTypeIds.Add(type.Id);
                dbContext.StakeholderTypes.Add(type);
            }

            var email = WebApiIntegrationTestData.Email();
            var user = AppUser.Create(email, "Ada", "Lovelace");
            (await identityService.CreateAsync(user, Password)).Succeeded.ShouldBeTrue();
            user.MarkEmailVerified();
            (await identityService.UpdateAsync(user)).Succeeded.ShouldBeTrue();
            _userIds.Add(user.Id);
            userIds.Add(user.Id);
            var typeId = dbContext.StakeholderTypes.Local.Single(item => item.TenantId == tenantId).Id;
            var stakeholder = Stakeholder.Create(user.Id, tenantId, country.Id, typeId, "Ada", "Lovelace");
            dbContext.Stakeholders.Add(stakeholder);
            stakeholderIds.Add(stakeholder.Id);
            _emails[stakeholder.Id] = email;
        }

        StakeholderId = stakeholderIds[0];
        OtherStakeholderId = stakeholderIds[1];
        ForeignStakeholderId = stakeholderIds[2];
        AdminStakeholderId = stakeholderIds[3];
        AdminUserId = userIds[3];
        var stakeholderAccount = BillingAccount.Create(TenantId, BillingAccountOwnerType.Stakeholder, StakeholderId, "Customer");
        var otherAccount = BillingAccount.Create(TenantId, BillingAccountOwnerType.Stakeholder, OtherStakeholderId, "Other customer");
        var tenantAccount = BillingAccount.Create(TenantId, BillingAccountOwnerType.Tenant, null, "Tenant");
        var foreignAccount = BillingAccount.Create(ForeignTenantId, BillingAccountOwnerType.Stakeholder, ForeignStakeholderId, "Foreign");
        dbContext.BillingAccounts.AddRange(stakeholderAccount, otherAccount, tenantAccount, foreignAccount);
        StakeholderAccountId = stakeholderAccount.Id;
        OtherStakeholderAccountId = otherAccount.Id;
        TenantAccountId = tenantAccount.Id;
        ForeignAccountId = foreignAccount.Id;

        var plan = SubscriptionPlan.Create(_planCode, "Financial documents plan", PlanPrice, NairaId, BillingInterval.Monthly, true);
        dbContext.SubscriptionPlans.Add(plan);
        _planId = plan.Id;
        var provider = PaymentProvider.Create("Financial documents provider", $"fin-docs-{Guid.CreateVersion7():N}", true);
        dbContext.PaymentProviders.Add(provider);
        _providerId = provider.Id;
        await dbContext.SaveChangesAsync();
    }

    private async Task<Guid> ResolveCurrencyAsync(AppDbContext dbContext, string code, string name)
    {
        var existing = await dbContext.Currencies.FirstOrDefaultAsync(item => item.CurrencyCode == code);
        if (existing is not null)
        {
            return existing.Id;
        }

        var currency = Currency.Create(code, name, true);
        dbContext.Currencies.Add(currency);
        await dbContext.SaveChangesAsync();
        _createdCurrencyIds.Add(currency.Id);
        return currency.Id;
    }

    private async Task CleanupAsync()
    {
        using var scope = CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenantIds = new[] { TenantId, ForeignTenantId };
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        await dbContext.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica");
        var invoiceIds = await dbContext.Invoices.IgnoreQueryFilters()
            .Where(item => tenantIds.Contains(item.TenantId)).Select(item => item.Id).ToListAsync();
        var subscriptionIds = await dbContext.Subscriptions.IgnoreQueryFilters()
            .Where(item => tenantIds.Contains(item.TenantId)).Select(item => item.Id).ToListAsync();
        await dbContext.Receipts.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        await dbContext.InvoiceLines.IgnoreQueryFilters().Where(item => invoiceIds.Contains(item.InvoiceId)).ExecuteDeleteAsync();
        await dbContext.Invoices.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        await dbContext.FinancialDocumentNumberSequences.Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        foreach (var tenantId in tenantIds)
        {
            var tenantText = tenantId.ToString();
            await dbContext.OutboxMessages.Where(item => item.Payload.Contains(tenantText)).ExecuteDeleteAsync();
        }

        await dbContext.TenantFinancialDocumentSettings.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        await dbContext.FinancialDocumentReconciliationRequests.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        var renewalIds = await dbContext.SubscriptionRenewals.Where(item => tenantIds.Contains(item.TenantId)).Select(item => item.Id).ToListAsync();
        await dbContext.SubscriptionRenewalAttempts.Where(item => renewalIds.Contains(item.RenewalId)).ExecuteDeleteAsync();
        await dbContext.SubscriptionRenewals.Where(item => renewalIds.Contains(item.Id)).ExecuteDeleteAsync();
        await dbContext.RecurringPaymentAuthorizations.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        var walletIds = await dbContext.Wallets.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).Select(item => item.Id).ToListAsync();
        await dbContext.WalletTransactions.IgnoreQueryFilters().Where(item => walletIds.Contains(item.WalletId)).ExecuteDeleteAsync();
        await dbContext.Wallets.IgnoreQueryFilters().Where(item => walletIds.Contains(item.Id)).ExecuteDeleteAsync();
        await dbContext.SubscriptionStatusHistory.Where(item => subscriptionIds.Contains(item.SubscriptionId)).ExecuteDeleteAsync();
        await dbContext.SubscriptionPeriods.Where(item => subscriptionIds.Contains(item.SubscriptionId)).ExecuteDeleteAsync();
        await dbContext.SubscriptionPurchases.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        await dbContext.Subscriptions.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        await dbContext.PaymentTransactions.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        await dbContext.BillingAccounts.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        var planIds = _additionalPlanIds.Append(_planId).ToArray();
        await dbContext.SubscriptionPlanPrices.IgnoreQueryFilters().Where(item => planIds.Contains(item.PlanId)).ExecuteDeleteAsync();
        await dbContext.SubscriptionPlans.IgnoreQueryFilters().Where(item => planIds.Contains(item.Id)).ExecuteDeleteAsync();
        await dbContext.Stakeholders.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.TenantId)).ExecuteDeleteAsync();
        await dbContext.StakeholderTypes.IgnoreQueryFilters().Where(item => _stakeholderTypeIds.Contains(item.Id)).ExecuteDeleteAsync();
        await dbContext.Countries.IgnoreQueryFilters().Where(item => item.Id == _countryId).ExecuteDeleteAsync();
        await dbContext.PaymentProviders.IgnoreQueryFilters().Where(item => item.Id == _providerId).ExecuteDeleteAsync();
        await dbContext.Currencies.IgnoreQueryFilters().Where(item => _createdCurrencyIds.Contains(item.Id)).ExecuteDeleteAsync();
        await dbContext.Tenants.IgnoreQueryFilters().Where(item => tenantIds.Contains(item.Id)).ExecuteDeleteAsync();

        // Users last and with foreign keys enforced again, so their role, claim and login rows cascade with them.
        await dbContext.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = origin");
        await dbContext.Users.Where(item => _userIds.Contains(item.Id)).ExecuteDeleteAsync();
        await transaction.CommitAsync();
    }
}
