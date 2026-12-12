using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Subscriptions.ReadModels;
using Microsoft.EntityFrameworkCore;

namespace BackendProjectTemplate.Infrastructure.Persistence;

public sealed class CustomerSubscriptionReadModelRepository(AppReadDbContext dbContext)
    : ICustomerSubscriptionReadModelRepository
{
    public async Task<CustomerSubscriptionPurchaseStatusReadModel?> GetPurchaseStatusAsync(
        CustomerSubscriptionPurchaseStatusRequest request,
        CancellationToken cancellationToken)
    {
        var purchaseStatus = await (
            from purchase in dbContext.SubscriptionPurchases.AsNoTracking()
            join account in dbContext.BillingAccounts.AsNoTracking()
                on new { purchase.TenantId, Id = purchase.BillingAccountId }
                equals new { account.TenantId, account.Id }
            join subscription in dbContext.Subscriptions.AsNoTracking() on purchase.SubscriptionId equals subscription.Id
            join payment in dbContext.PaymentTransactions.AsNoTracking() on purchase.PaymentTransactionId equals payment.Id
            join provider in dbContext.PaymentProviders.AsNoTracking() on payment.PaymentProviderId equals provider.Id
            join currency in dbContext.Currencies.AsNoTracking() on payment.CurrencyId equals currency.Id
            // X-Tenant-Id is not proof of membership: the stakeholder must itself be persisted in the account's tenant.
            where purchase.Id == request.PurchaseId &&
                purchase.TenantId == request.TenantId &&
                account.OwnerType == request.BillingAccountOwnerType &&
                (account.OwnerType == BillingAccountOwnerType.Tenant || account.StakeholderId == request.StakeholderId) &&
                dbContext.Stakeholders.Any(stakeholder => stakeholder.Id == request.StakeholderId && stakeholder.TenantId == account.TenantId)
            select new CustomerSubscriptionPurchaseStatusReadModel(
                purchase.Id,
                subscription.Id,
                payment.MerchantReference,
                payment.PaymentStatus,
                payment.PaymentMethodType,
                provider.ProviderName,
                payment.Amount,
                currency.CurrencyCode,
                payment.ExpiresAtUtc,
                payment.CompletedAtUtc,
                purchase.FulfilledAtUtc,
                purchase.FulfillmentBlockedAtUtc,
                purchase.FulfillmentBlockedReason,
                subscription.Status,
                subscription.CurrentPeriodEndUtc,
                purchase.CreatedAtUtc,
                purchase.UpdatedAtUtc,
                payment.Id))
            .FirstOrDefaultAsync(cancellationToken);
        if (purchaseStatus is null)
        {
            return null;
        }

        var references = (await PaymentFinancialDocumentReferences.ForPaymentsAsync(
                dbContext,
                request.TenantId,
                [purchaseStatus.PaymentTransactionId!.Value],
                cancellationToken))
            .GetValueOrDefault(purchaseStatus.PaymentTransactionId.Value) ?? PaymentFinancialDocumentReferences.References.None;
        return purchaseStatus with
        {
            InvoiceId = references.InvoiceId,
            InvoiceNumber = references.InvoiceNumber,
            ReceiptId = references.ReceiptId,
            ReceiptNumber = references.ReceiptNumber
        };
    }

    public async Task<CustomerBillingHistoryPage> GetBillingHistoryAsync(
        CustomerBillingHistoryRequest request,
        CancellationToken cancellationToken)
    {
        var purchases =
            from purchase in dbContext.SubscriptionPurchases.AsNoTracking()
            join account in dbContext.BillingAccounts.AsNoTracking()
                on new { purchase.TenantId, Id = purchase.BillingAccountId }
                equals new { account.TenantId, account.Id }
            join subscription in dbContext.Subscriptions.AsNoTracking() on purchase.SubscriptionId equals subscription.Id
            join plan in dbContext.SubscriptionPlans.AsNoTracking() on purchase.PlanId equals plan.Id
            join payment in dbContext.PaymentTransactions.AsNoTracking() on purchase.PaymentTransactionId equals payment.Id
            join provider in dbContext.PaymentProviders.AsNoTracking() on payment.PaymentProviderId equals provider.Id
            join currency in dbContext.Currencies.AsNoTracking() on payment.CurrencyId equals currency.Id
            join period in dbContext.SubscriptionPeriods.AsNoTracking()
                on payment.Id equals period.PaymentTransactionId into periodGroup
            from period in periodGroup.DefaultIfEmpty()
            where purchase.TenantId == request.TenantId &&
                account.OwnerType == request.BillingAccountOwnerType &&
                (account.OwnerType == BillingAccountOwnerType.Tenant || account.StakeholderId == request.StakeholderId) &&
                dbContext.Stakeholders.Any(stakeholder => stakeholder.Id == request.StakeholderId && stakeholder.TenantId == account.TenantId)
            select new CustomerBillingHistoryProjection
            {
                PaymentTransactionId = payment.Id,
                SubscriptionId = subscription.Id,
                PlanCode = purchase.PlanCode,
                PlanName = plan.Name,
                BillingPeriodStartUtc = period == null ? null : period.PeriodStartUtc,
                BillingPeriodEndUtc = period == null ? null : period.PeriodEndUtc,
                Amount = payment.Amount,
                CurrencyCode = currency.CurrencyCode,
                PaymentStatus = payment.PaymentStatus,
                PaymentProviderName = provider.ProviderName,
                PaidAtUtc = payment.CompletedAtUtc,
                MerchantReference = payment.MerchantReference,
                CreatedAtUtc = payment.CreatedAtUtc
            };

        var renewals =
            from attempt in dbContext.SubscriptionRenewalAttempts.AsNoTracking()
            join renewal in dbContext.SubscriptionRenewals.AsNoTracking() on attempt.RenewalId equals renewal.Id
            join account in dbContext.BillingAccounts.AsNoTracking()
                on new { renewal.TenantId, Id = renewal.BillingAccountId }
                equals new { account.TenantId, account.Id }
            join subscription in dbContext.Subscriptions.AsNoTracking() on renewal.SubscriptionId equals subscription.Id
            join plan in dbContext.SubscriptionPlans.AsNoTracking() on subscription.PlanId equals plan.Id
            join payment in dbContext.PaymentTransactions.AsNoTracking() on attempt.PaymentTransactionId equals payment.Id
            join provider in dbContext.PaymentProviders.AsNoTracking() on payment.PaymentProviderId equals provider.Id
            join currency in dbContext.Currencies.AsNoTracking() on payment.CurrencyId equals currency.Id
            join period in dbContext.SubscriptionPeriods.AsNoTracking()
                on payment.Id equals period.PaymentTransactionId into periodGroup
            from period in periodGroup.DefaultIfEmpty()
            where renewal.TenantId == request.TenantId &&
                account.OwnerType == request.BillingAccountOwnerType &&
                (account.OwnerType == BillingAccountOwnerType.Tenant || account.StakeholderId == request.StakeholderId) &&
                dbContext.Stakeholders.Any(stakeholder => stakeholder.Id == request.StakeholderId && stakeholder.TenantId == account.TenantId)
            select new CustomerBillingHistoryProjection
            {
                PaymentTransactionId = payment.Id,
                SubscriptionId = subscription.Id,
                PlanCode = plan.Code,
                PlanName = plan.Name,
                BillingPeriodStartUtc = period == null ? renewal.TargetPeriodStartUtc : period.PeriodStartUtc,
                BillingPeriodEndUtc = period == null ? renewal.TargetPeriodEndUtc : period.PeriodEndUtc,
                Amount = payment.Amount,
                CurrencyCode = currency.CurrencyCode,
                PaymentStatus = payment.PaymentStatus,
                PaymentProviderName = provider.ProviderName,
                PaidAtUtc = payment.CompletedAtUtc,
                MerchantReference = payment.MerchantReference,
                CreatedAtUtc = payment.CreatedAtUtc
            };

        var query = purchases.Concat(renewals);
        if (request.CursorCreatedAtUtc.HasValue && request.CursorPaymentTransactionId.HasValue)
        {
            var cursorCreatedAtUtc = request.CursorCreatedAtUtc.Value;
            var cursorPaymentTransactionId = request.CursorPaymentTransactionId.Value;
            query = query.Where(item =>
                item.CreatedAtUtc < cursorCreatedAtUtc ||
                (item.CreatedAtUtc == cursorCreatedAtUtc && item.PaymentTransactionId.CompareTo(cursorPaymentTransactionId) < 0));
        }

        var items = await query
            .OrderByDescending(item => item.CreatedAtUtc)
            .ThenByDescending(item => item.PaymentTransactionId)
            .Take(request.Limit + 1)
            .Select(item => new CustomerBillingHistoryItemReadModel(
                item.PaymentTransactionId,
                item.SubscriptionId,
                item.PlanCode,
                item.PlanName,
                item.BillingPeriodStartUtc,
                item.BillingPeriodEndUtc,
                item.Amount,
                item.CurrencyCode,
                item.PaymentStatus,
                item.PaymentProviderName,
                item.PaidAtUtc,
                item.MerchantReference,
                item.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        var hasMore = items.Count > request.Limit;
        if (hasMore)
        {
            items.RemoveAt(items.Count - 1);
        }

        // Document references are resolved for the page only, with batched lookups (no per-row queries).
        var references = await PaymentFinancialDocumentReferences.ForPaymentsAsync(
            dbContext,
            request.TenantId,
            items.Select(item => item.PaymentTransactionId).ToArray(),
            cancellationToken);
        var enriched = items
            .Select(item =>
            {
                var reference = references.GetValueOrDefault(item.PaymentTransactionId) ?? PaymentFinancialDocumentReferences.References.None;
                return item with
                {
                    InvoiceId = reference.InvoiceId,
                    InvoiceNumber = reference.InvoiceNumber,
                    ReceiptId = reference.ReceiptId,
                    ReceiptNumber = reference.ReceiptNumber
                };
            })
            .ToList();
        return new CustomerBillingHistoryPage(enriched, hasMore);
    }
    private sealed class CustomerBillingHistoryProjection
    {
        public Guid PaymentTransactionId { get; init; }
        public Guid SubscriptionId { get; init; }
        public string PlanCode { get; init; } = string.Empty;
        public string PlanName { get; init; } = string.Empty;
        public DateTimeOffset? BillingPeriodStartUtc { get; init; }
        public DateTimeOffset? BillingPeriodEndUtc { get; init; }
        public decimal Amount { get; init; }
        public string CurrencyCode { get; init; } = string.Empty;
        public Contracts.Payments.PaymentStatus PaymentStatus { get; init; }
        public string PaymentProviderName { get; init; } = string.Empty;
        public DateTimeOffset? PaidAtUtc { get; init; }
        public string MerchantReference { get; init; } = string.Empty;
        public DateTimeOffset CreatedAtUtc { get; init; }
    }
}
