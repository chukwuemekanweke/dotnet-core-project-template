using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace BackendProjectTemplate.Infrastructure.Persistence;

/// <summary>
/// Reads invoices and receipts in two phases. Phase one applies the access scope, filters, ordering (always completed by
/// the document id) and keyset continuation in a single query that returns only ids and sort keys, with no count. Phase two
/// loads the page's documents and their references with a fixed number of batched lookups keyed by those ids, so a
/// page never issues per-row queries. Every lookup re-checks the document's tenant before a reference is attached.
/// </summary>
public sealed class FinancialDocumentReadModelRepository(AppReadDbContext dbContext) : IFinancialDocumentReadModelRepository
{
    private const string LikeEscapeCharacter = "\\";

    public async Task<InvoiceListPage> ListInvoicesAsync(InvoiceListRequest request, CancellationToken cancellationToken)
    {
        var query = FilterInvoices(ScopeInvoices(request.Scope), request);
        var (ids, next) = await PageInvoicesAsync(query, request, cancellationToken);
        if (ids.Count == 0)
        {
            return new InvoiceListPage([], null);
        }

        // Reapply the access scope during hydration. The ids came from a scoped query, but authorization must remain
        // true at the second database read as membership/account ownership can change between phases.
        var rows = await LoadInvoiceRowsAsync(
            ScopeInvoices(request.Scope).Where(invoice => ids.Contains(invoice.Id)),
            cancellationToken);
        var items = await BuildInvoiceItemsAsync(rows, cancellationToken);
        var byId = items.ToDictionary(item => item.Id);
        return new InvoiceListPage(ids.Where(byId.ContainsKey).Select(id => byId[id]).ToArray(), next);
    }

    public async Task<InvoiceDetailReadModel?> GetInvoiceAsync(
        FinancialDocumentAccessScope scope,
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        var rows = await LoadInvoiceRowsAsync(
            ScopeInvoices(scope).Where(invoice => invoice.Id == invoiceId),
            cancellationToken);
        if (rows.Count == 0)
        {
            return null;
        }

        var row = rows[0];
        var summary = (await BuildInvoiceItemsAsync(rows, cancellationToken))[0];
        var lines = await LoadLinesAsync([row.Id], cancellationToken);
        var accountName = await dbContext.BillingAccounts.AsNoTracking()
            .Where(account => account.TenantId == row.TenantId && account.Id == row.BillingAccountId)
            .Select(account => account.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);
        var settlement = row.SettlementPaymentTransactionId.HasValue
            ? (await LoadPaymentsAsync([row.SettlementPaymentTransactionId.Value], cancellationToken))
                .GetValueOrDefault(row.SettlementPaymentTransactionId.Value)
            : null;
        return new InvoiceDetailReadModel(
            summary,
            row.Issuer,
            row.Recipient,
            lines.GetValueOrDefault(row.Id) ?? [],
            accountName ?? string.Empty,
            row.SourcePaymentTransactionId,
            row.SettlementPaymentTransactionId,
            settlement is not null && settlement.TenantId == row.TenantId ? settlement.ToReadModel() : null,
            row.VoidReason,
            row.VoidedBy,
            row.LastStatusTransitionAtUtc,
            row.CreatedAtUtc,
            row.DocumentVersion);
    }

    public async Task<IReadOnlyList<InvoiceSummaryStatisticsReadModel>> GetAdminInvoiceStatisticsAsync(
        AdminInvoiceStatisticsRequest request,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Invoices.AsNoTracking().Where(invoice =>
            invoice.Status != InvoiceStatus.Draft &&
            invoice.Status != InvoiceStatus.Void &&
            invoice.PublicNumber != null);
        if (request.TenantId.HasValue)
        {
            query = query.Where(invoice => invoice.TenantId == request.TenantId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.CurrencyCode))
        {
            var currencyCode = request.CurrencyCode.Trim().ToUpperInvariant();
            query = query.Where(invoice => invoice.CurrencyCode == currencyCode);
        }

        if (request.IssuedFromUtc.HasValue)
        {
            query = query.Where(invoice => invoice.IssuedAtUtc >= request.IssuedFromUtc.Value);
        }

        if (request.IssuedToUtc.HasValue)
        {
            query = query.Where(invoice => invoice.IssuedAtUtc < request.IssuedToUtc.Value);
        }

        var now = request.NowUtc;
        return await query
            .GroupBy(invoice => new { invoice.CurrencyCode, invoice.CurrencyDecimalPlaces })
            .OrderBy(group => group.Key.CurrencyCode)
            .Select(group => new InvoiceSummaryStatisticsReadModel(
                group.Key.CurrencyCode,
                group.Key.CurrencyDecimalPlaces,
                group.Count(),
                group.Sum(invoice => invoice.GrandTotal),
                group.Sum(invoice => invoice.Status == InvoiceStatus.Paid ? invoice.GrandTotal : 0m),
                group.Sum(invoice =>
                    invoice.Status == InvoiceStatus.Issued || invoice.Status == InvoiceStatus.Overdue
                        ? invoice.GrandTotal
                        : 0m),
                group.Sum(invoice =>
                    invoice.Status == InvoiceStatus.Overdue ||
                    (invoice.Status == InvoiceStatus.Issued && invoice.DueAtUtc != null && invoice.DueAtUtc < now)
                        ? invoice.GrandTotal
                        : 0m)))
            .ToListAsync(cancellationToken);
    }

    public async Task<ReceiptListPage> ListReceiptsAsync(ReceiptListRequest request, CancellationToken cancellationToken)
    {
        var query = FilterReceipts(ScopeReceipts(request.Scope), request);
        var (ids, next) = await PageReceiptsAsync(query, request, cancellationToken);
        if (ids.Count == 0)
        {
            return new ReceiptListPage([], null);
        }

        var rows = await LoadReceiptRowsAsync(
            ScopeReceipts(request.Scope).Where(receipt => ids.Contains(receipt.Id)),
            cancellationToken);
        var items = (await BuildReceiptItemsAsync(rows, cancellationToken)).Items;
        var byId = items.ToDictionary(item => item.Id);
        return new ReceiptListPage(ids.Where(byId.ContainsKey).Select(id => byId[id]).ToArray(), next);
    }

    public async Task<ReceiptDetailReadModel?> GetReceiptAsync(
        FinancialDocumentAccessScope scope,
        Guid receiptId,
        CancellationToken cancellationToken)
    {
        var rows = await LoadReceiptRowsAsync(
            ScopeReceipts(scope).Where(receipt => receipt.Id == receiptId),
            cancellationToken);
        if (rows.Count == 0)
        {
            return null;
        }

        var row = rows[0];
        var (items, invoices) = await BuildReceiptItemsAsync(rows, cancellationToken);
        var summary = items[0];
        InvoiceBreakdownReadModel? breakdown = null;
        if (summary.Invoice is not null && invoices.TryGetValue(summary.Invoice.Id, out var invoice))
        {
            var lines = await LoadLinesAsync([invoice.Id], cancellationToken);
            breakdown = new InvoiceBreakdownReadModel(
                invoice.Subtotal,
                invoice.TotalDiscount,
                invoice.TaxAmount,
                invoice.GrandTotal,
                lines.GetValueOrDefault(invoice.Id) ?? []);
        }

        var accountName = await dbContext.BillingAccounts.AsNoTracking()
            .Where(account => account.TenantId == row.TenantId && account.Id == row.BillingAccountId)
            .Select(account => account.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);
        return new ReceiptDetailReadModel(
            summary,
            row.Issuer,
            row.Recipient,
            accountName ?? string.Empty,
            breakdown,
            row.DocumentVersion);
    }

    private IQueryable<Invoice> ScopeInvoices(FinancialDocumentAccessScope scope)
    {
        var invoices = dbContext.Invoices.AsNoTracking();
        if (scope.IsAdministrative)
        {
            return invoices;
        }

        var accounts = CustomerBillingAccountAccess.Accessible(
            dbContext,
            scope.CustomerTenantId!.Value,
            scope.CustomerStakeholderId!.Value,
            scope.CustomerOwnerType);

        // Customers only ever see issued documents: a draft is not an invoice yet.
        return invoices.Where(invoice =>
            invoice.Status != InvoiceStatus.Draft &&
            invoice.PublicNumber != null &&
            accounts.Any(account => account.TenantId == invoice.TenantId && account.Id == invoice.BillingAccountId));
    }

    private IQueryable<Receipt> ScopeReceipts(FinancialDocumentAccessScope scope)
    {
        var receipts = dbContext.Receipts.AsNoTracking();
        if (scope.IsAdministrative)
        {
            return receipts;
        }

        var accounts = CustomerBillingAccountAccess.Accessible(
            dbContext,
            scope.CustomerTenantId!.Value,
            scope.CustomerStakeholderId!.Value,
            scope.CustomerOwnerType);
        return receipts.Where(receipt =>
            accounts.Any(account => account.TenantId == receipt.TenantId && account.Id == receipt.BillingAccountId));
    }

    private IQueryable<Invoice> FilterInvoices(IQueryable<Invoice> query, InvoiceListRequest request)
    {
        var now = request.NowUtc;
        query = request.Status switch
        {
            // Drafts carry no number and are not invoices for anyone but an administrator who asks for them.
            InvoiceDisplayStatus.Draft => query.Where(invoice => invoice.Status == InvoiceStatus.Draft),
            InvoiceDisplayStatus.Issued => query.Where(invoice =>
                invoice.Status == InvoiceStatus.Issued && (invoice.DueAtUtc == null || invoice.DueAtUtc >= now)),
            InvoiceDisplayStatus.Overdue => query.Where(IsOverdue(now)),
            InvoiceDisplayStatus.Paid => query.Where(invoice => invoice.Status == InvoiceStatus.Paid),
            InvoiceDisplayStatus.Void => query.Where(invoice => invoice.Status == InvoiceStatus.Void),
            _ => query.Where(invoice => invoice.Status != InvoiceStatus.Draft)
        };

        if (request.Overdue == true)
        {
            query = query.Where(IsOverdue(now));
        }
        else if (request.Overdue == false)
        {
            query = query.Where(invoice =>
                !(invoice.Status == InvoiceStatus.Overdue ||
                    (invoice.Status == InvoiceStatus.Issued && invoice.DueAtUtc != null && invoice.DueAtUtc < now)));
        }

        if (!string.IsNullOrWhiteSpace(request.Number))
        {
            var pattern = ContainsPattern(request.Number);
            query = query.Where(invoice => EF.Functions.ILike(invoice.PublicNumber!, pattern, LikeEscapeCharacter));
        }

        if (request.TenantId.HasValue)
        {
            query = query.Where(invoice => invoice.TenantId == request.TenantId.Value);
        }

        if (request.BillingAccountId.HasValue)
        {
            query = query.Where(invoice => invoice.BillingAccountId == request.BillingAccountId.Value);
        }

        if (request.StakeholderId.HasValue)
        {
            var stakeholderId = request.StakeholderId.Value;
            query = query.Where(invoice => dbContext.BillingAccounts.Any(account =>
                account.TenantId == invoice.TenantId &&
                account.Id == invoice.BillingAccountId &&
                account.StakeholderId == stakeholderId));
        }

        if (!string.IsNullOrWhiteSpace(request.Customer))
        {
            var pattern = ContainsPattern(request.Customer);
            query = query.Where(invoice =>
                EF.Functions.ILike(invoice.Recipient!.Name, pattern, LikeEscapeCharacter) ||
                EF.Functions.ILike(invoice.Recipient!.Email!, pattern, LikeEscapeCharacter) ||
                dbContext.BillingAccounts.Any(account =>
                    account.TenantId == invoice.TenantId &&
                    account.Id == invoice.BillingAccountId &&
                    EF.Functions.ILike(account.DisplayName, pattern, LikeEscapeCharacter)));
        }

        if (request.SourceType.HasValue)
        {
            query = query.Where(invoice => invoice.SourceType == request.SourceType.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.CurrencyCode))
        {
            query = query.Where(invoice => invoice.CurrencyCode == request.CurrencyCode);
        }

        if (request.IssuedFromUtc.HasValue)
        {
            query = query.Where(invoice => invoice.IssuedAtUtc >= request.IssuedFromUtc.Value);
        }

        if (request.IssuedToUtc.HasValue)
        {
            query = query.Where(invoice => invoice.IssuedAtUtc < request.IssuedToUtc.Value);
        }

        if (request.DueFromUtc.HasValue)
        {
            query = query.Where(invoice => invoice.DueAtUtc >= request.DueFromUtc.Value);
        }

        if (request.DueToUtc.HasValue)
        {
            query = query.Where(invoice => invoice.DueAtUtc < request.DueToUtc.Value);
        }

        if (request.PaidFromUtc.HasValue)
        {
            query = query.Where(invoice => invoice.PaidAtUtc >= request.PaidFromUtc.Value);
        }

        if (request.PaidToUtc.HasValue)
        {
            query = query.Where(invoice => invoice.PaidAtUtc < request.PaidToUtc.Value);
        }

        return query;
    }

    private IQueryable<Receipt> FilterReceipts(IQueryable<Receipt> query, ReceiptListRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.Number))
        {
            var pattern = ContainsPattern(request.Number);
            query = query.Where(receipt => EF.Functions.ILike(receipt.PublicNumber, pattern, LikeEscapeCharacter));
        }

        if (request.TenantId.HasValue)
        {
            query = query.Where(receipt => receipt.TenantId == request.TenantId.Value);
        }

        if (request.BillingAccountId.HasValue)
        {
            query = query.Where(receipt => receipt.BillingAccountId == request.BillingAccountId.Value);
        }

        if (request.StakeholderId.HasValue)
        {
            var stakeholderId = request.StakeholderId.Value;
            query = query.Where(receipt => dbContext.BillingAccounts.Any(account =>
                account.TenantId == receipt.TenantId &&
                account.Id == receipt.BillingAccountId &&
                account.StakeholderId == stakeholderId));
        }

        if (!string.IsNullOrWhiteSpace(request.Customer))
        {
            var pattern = ContainsPattern(request.Customer);
            query = query.Where(receipt =>
                EF.Functions.ILike(receipt.Recipient.Name, pattern, LikeEscapeCharacter) ||
                EF.Functions.ILike(receipt.Recipient.Email!, pattern, LikeEscapeCharacter) ||
                dbContext.BillingAccounts.Any(account =>
                    account.TenantId == receipt.TenantId &&
                    account.Id == receipt.BillingAccountId &&
                    EF.Functions.ILike(account.DisplayName, pattern, LikeEscapeCharacter)));
        }

        query = request.Source switch
        {
            ReceiptSource.WalletTopUp => query.Where(receipt => dbContext.PaymentTransactions.Any(payment =>
                payment.TenantId == receipt.TenantId &&
                payment.Id == receipt.PaymentTransactionId &&
                payment.PaymentIntent == PaymentIntent.WalletTopUp)),
            ReceiptSource.SubscriptionRenewal => query.Where(receipt => dbContext.SubscriptionRenewalAttempts.Any(attempt =>
                attempt.PaymentTransactionId == receipt.PaymentTransactionId)),
            ReceiptSource.SubscriptionPurchase => query.Where(receipt => dbContext.SubscriptionPurchases.Any(purchase =>
                purchase.TenantId == receipt.TenantId &&
                purchase.PaymentTransactionId == receipt.PaymentTransactionId)),
            _ => query
        };

        if (!string.IsNullOrWhiteSpace(request.CurrencyCode))
        {
            query = query.Where(receipt => receipt.CurrencyCode == request.CurrencyCode);
        }

        if (request.IssuedFromUtc.HasValue)
        {
            query = query.Where(receipt => receipt.IssuedAtUtc >= request.IssuedFromUtc.Value);
        }

        if (request.IssuedToUtc.HasValue)
        {
            query = query.Where(receipt => receipt.IssuedAtUtc < request.IssuedToUtc.Value);
        }

        if (request.PaidFromUtc.HasValue)
        {
            query = query.Where(receipt => receipt.VerifiedPaymentAtUtc >= request.PaidFromUtc.Value);
        }

        if (request.PaidToUtc.HasValue)
        {
            query = query.Where(receipt => receipt.VerifiedPaymentAtUtc < request.PaidToUtc.Value);
        }

        return query;
    }

    private static Expression<Func<Invoice, bool>> IsOverdue(DateTimeOffset now) =>
        invoice => invoice.Status == InvoiceStatus.Overdue ||
            (invoice.Status == InvoiceStatus.Issued && invoice.DueAtUtc != null && invoice.DueAtUtc < now);

    /// <summary>Pages invoice ids by the requested sort key, then id, in the same direction.</summary>
    private static Task<(IReadOnlyList<Guid> Ids, FinancialDocumentListPosition? Next)> PageInvoicesAsync(
        IQueryable<Invoice> query,
        InvoiceListRequest request,
        CancellationToken cancellationToken) =>
        request.SortBy switch
        {
            InvoiceSortField.DueAt => ByTimestamp(query, invoice => invoice.DueAtUtc, request.SortDirection, request.After, request.Limit, cancellationToken),
            InvoiceSortField.PaidAt => ByTimestamp(query, invoice => invoice.PaidAtUtc, request.SortDirection, request.After, request.Limit, cancellationToken),
            InvoiceSortField.Total => ByAmount(query, invoice => invoice.GrandTotal, request.SortDirection, request.After, request.Limit, cancellationToken),
            InvoiceSortField.Number => ByNumber(query, invoice => invoice.PublicNumber, request.SortDirection, request.After, request.Limit, cancellationToken),
            _ => ByTimestamp(query, invoice => invoice.IssuedAtUtc, request.SortDirection, request.After, request.Limit, cancellationToken)
        };

    /// <summary>Pages receipt ids by the requested sort key, then id, in the same direction.</summary>
    private static Task<(IReadOnlyList<Guid> Ids, FinancialDocumentListPosition? Next)> PageReceiptsAsync(
        IQueryable<Receipt> query,
        ReceiptListRequest request,
        CancellationToken cancellationToken) =>
        request.SortBy switch
        {
            ReceiptSortField.PaidAt => ByTimestamp(query, receipt => receipt.VerifiedPaymentAtUtc, request.SortDirection, request.After, request.Limit, cancellationToken),
            ReceiptSortField.Amount => ByAmount(query, receipt => receipt.AmountReceived, request.SortDirection, request.After, request.Limit, cancellationToken),
            ReceiptSortField.Number => ByNumber(query, receipt => receipt.PublicNumber, request.SortDirection, request.After, request.Limit, cancellationToken),
            _ => ByTimestamp(query, receipt => receipt.IssuedAtUtc, request.SortDirection, request.After, request.Limit, cancellationToken)
        };

    private static Task<(IReadOnlyList<Guid> Ids, FinancialDocumentListPosition? Next)> ByTimestamp<TDocument>(
        IQueryable<TDocument> query,
        Expression<Func<TDocument, DateTimeOffset?>> key,
        FinancialDocumentSortDirection direction,
        FinancialDocumentListPosition? after,
        int limit,
        CancellationToken cancellationToken)
        where TDocument : Domain.Common.Entities.Entity =>
        FinancialDocumentKeyset.PageAsync(
            query, key, position => position.Timestamp, (value, id) => new FinancialDocumentListPosition(value, null, null, id),
            direction, after, limit, cancellationToken);

    private static Task<(IReadOnlyList<Guid> Ids, FinancialDocumentListPosition? Next)> ByAmount<TDocument>(
        IQueryable<TDocument> query,
        Expression<Func<TDocument, decimal?>> key,
        FinancialDocumentSortDirection direction,
        FinancialDocumentListPosition? after,
        int limit,
        CancellationToken cancellationToken)
        where TDocument : Domain.Common.Entities.Entity =>
        FinancialDocumentKeyset.PageAsync(
            query, key, position => position.Amount, (value, id) => new FinancialDocumentListPosition(null, value, null, id),
            direction, after, limit, cancellationToken);

    private static Task<(IReadOnlyList<Guid> Ids, FinancialDocumentListPosition? Next)> ByNumber<TDocument>(
        IQueryable<TDocument> query,
        Expression<Func<TDocument, string?>> key,
        FinancialDocumentSortDirection direction,
        FinancialDocumentListPosition? after,
        int limit,
        CancellationToken cancellationToken)
        where TDocument : Domain.Common.Entities.Entity =>
        FinancialDocumentKeyset.PageAsync(
            query, key, position => position.Number, (value, id) => new FinancialDocumentListPosition(null, null, value, id),
            direction, after, limit, cancellationToken);

    private static string ContainsPattern(string value) => $"%{EscapeLikePattern(value.Trim())}%";

    private static string EscapeLikePattern(string value) =>
        value
            .Replace(LikeEscapeCharacter, LikeEscapeCharacter + LikeEscapeCharacter, StringComparison.Ordinal)
            .Replace("%", LikeEscapeCharacter + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscapeCharacter + "_", StringComparison.Ordinal);

    private static Task<List<InvoiceRow>> LoadInvoiceRowsAsync(IQueryable<Invoice> invoices, CancellationToken cancellationToken) =>
        invoices
            .Select(invoice => new InvoiceRow
            {
                Id = invoice.Id,
                TenantId = invoice.TenantId,
                BillingAccountId = invoice.BillingAccountId,
                BillingAccountOwnerType = invoice.BillingAccountOwnerType,
                Number = invoice.PublicNumber,
                Status = invoice.Status,
                SourceType = invoice.SourceType,
                SubscriptionPurchaseId = invoice.SubscriptionPurchaseId,
                SubscriptionRenewalId = invoice.SubscriptionRenewalId,
                SourcePaymentTransactionId = invoice.SourcePaymentTransactionId,
                SettlementPaymentTransactionId = invoice.SettlementPaymentTransactionId,
                Issuer = invoice.Issuer == null
                    ? null
                    : new DocumentPartyReadModel(
                        invoice.Issuer.Name,
                        invoice.Issuer.AddressLine1,
                        invoice.Issuer.AddressLine2,
                        invoice.Issuer.City,
                        invoice.Issuer.Region,
                        invoice.Issuer.PostalCode,
                        invoice.Issuer.CountryCode,
                        invoice.Issuer.Email,
                        invoice.Issuer.Phone,
                        invoice.Issuer.TaxIdentifier),
                Recipient = invoice.Recipient == null
                    ? null
                    : new DocumentPartyReadModel(
                        invoice.Recipient.Name,
                        invoice.Recipient.AddressLine1,
                        invoice.Recipient.AddressLine2,
                        invoice.Recipient.City,
                        invoice.Recipient.Region,
                        invoice.Recipient.PostalCode,
                        invoice.Recipient.CountryCode,
                        invoice.Recipient.Email,
                        invoice.Recipient.Phone,
                        invoice.Recipient.TaxIdentifier),
                CurrencyCode = invoice.CurrencyCode,
                CurrencyDecimalPlaces = invoice.CurrencyDecimalPlaces,
                Subtotal = invoice.Subtotal,
                TotalDiscount = invoice.TotalDiscount,
                TaxAmount = invoice.TaxAmount,
                GrandTotal = invoice.GrandTotal,
                IssuedAtUtc = invoice.IssuedAtUtc,
                DueAtUtc = invoice.DueAtUtc,
                PaidAtUtc = invoice.PaidAtUtc,
                VoidedAtUtc = invoice.VoidedAtUtc,
                VoidReason = invoice.VoidReason,
                VoidedBy = invoice.VoidedBy,
                LastStatusTransitionAtUtc = invoice.LastStatusTransitionAtUtc,
                CreatedAtUtc = invoice.CreatedAtUtc,
                DocumentVersion = invoice.DocumentVersion
            })
            .ToListAsync(cancellationToken);

    private async Task<IReadOnlyList<InvoiceListItemReadModel>> BuildInvoiceItemsAsync(
        IReadOnlyList<InvoiceRow> rows,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var invoiceIds = rows.Select(row => row.Id).ToArray();
        var purchaseIds = rows.Where(row => row.SubscriptionPurchaseId.HasValue).Select(row => row.SubscriptionPurchaseId!.Value).Distinct().ToArray();
        var renewalIds = rows.Where(row => row.SubscriptionRenewalId.HasValue).Select(row => row.SubscriptionRenewalId!.Value).Distinct().ToArray();
        var settlementIds = rows.Where(row => row.SettlementPaymentTransactionId.HasValue).Select(row => row.SettlementPaymentTransactionId!.Value).Distinct().ToArray();
        var tenantIds = rows.Select(row => row.TenantId).Distinct().ToArray();

        var descriptions = (await dbContext.InvoiceLines.AsNoTracking()
                .Where(line => invoiceIds.Contains(line.InvoiceId))
                .Select(line => new { line.InvoiceId, line.Sequence, line.Description })
                .ToListAsync(cancellationToken))
            .GroupBy(line => line.InvoiceId)
            .ToDictionary(group => group.Key, group => group.OrderBy(line => line.Sequence).First().Description);
        var purchases = await LoadPurchasesAsync(purchase => purchaseIds.Contains(purchase.Id), cancellationToken);
        var renewals = await LoadRenewalsAsync(renewalIds, cancellationToken);
        var receipts = await LoadReceiptReferencesAsync(tenantIds, settlementIds, cancellationToken);
        var periods = await LoadPeriodsAsync(purchases.Values.Select(purchase => purchase.PaymentTransactionId).ToArray(), cancellationToken);

        return rows.Select(row =>
        {
            FinancialDocumentSubscriptionReadModel? subscription = null;
            InvoiceCollectionReadModel? collection = null;
            if (row.SubscriptionPurchaseId.HasValue &&
                purchases.TryGetValue(row.SubscriptionPurchaseId.Value, out var purchase) &&
                purchase.TenantId == row.TenantId)
            {
                var period = periods.GetValueOrDefault(purchase.PaymentTransactionId);
                subscription = new FinancialDocumentSubscriptionReadModel(
                    purchase.SubscriptionId,
                    purchase.Id,
                    null,
                    purchase.PlanCode,
                    purchase.PlanName,
                    purchase.BillingInterval,
                    period?.StartUtc,
                    period?.EndUtc);
            }
            else if (row.SubscriptionRenewalId.HasValue &&
                renewals.TryGetValue(row.SubscriptionRenewalId.Value, out var renewal) &&
                renewal.TenantId == row.TenantId)
            {
                subscription = new FinancialDocumentSubscriptionReadModel(
                    renewal.SubscriptionId,
                    null,
                    renewal.Id,
                    renewal.PlanCode,
                    renewal.PlanName,
                    renewal.BillingInterval,
                    renewal.TargetPeriodStartUtc,
                    renewal.TargetPeriodEndUtc);
                collection = new InvoiceCollectionReadModel(
                    renewal.Status,
                    renewal.NextRetryAtUtc,
                    renewal.CollectionDeadlineUtc,
                    renewal.HasUnresolvedAttempt,
                    renewal.HasSucceededAttempt);
            }

            var receipt = row.SettlementPaymentTransactionId.HasValue
                ? receipts.FirstOrDefault(candidate =>
                    candidate.TenantId == row.TenantId &&
                    candidate.PaymentTransactionId == row.SettlementPaymentTransactionId.Value)
                : null;
            return new InvoiceListItemReadModel(
                row.Id,
                row.TenantId,
                row.BillingAccountId,
                row.BillingAccountOwnerType,
                row.Number,
                row.Status,
                row.SourceType,
                descriptions.GetValueOrDefault(row.Id),
                row.Recipient?.Name,
                row.Recipient?.Email,
                row.CurrencyCode,
                row.CurrencyDecimalPlaces,
                row.Subtotal,
                row.TotalDiscount,
                row.TaxAmount,
                row.GrandTotal,
                row.IssuedAtUtc,
                row.DueAtUtc,
                row.PaidAtUtc,
                row.VoidedAtUtc,
                subscription,
                collection,
                receipt is null ? null : new FinancialDocumentReferenceReadModel(receipt.Id, receipt.Number));
        }).ToArray();
    }

    private static Task<List<ReceiptRow>> LoadReceiptRowsAsync(IQueryable<Receipt> receipts, CancellationToken cancellationToken) =>
        receipts
            .Select(receipt => new ReceiptRow
            {
                Id = receipt.Id,
                TenantId = receipt.TenantId,
                BillingAccountId = receipt.BillingAccountId,
                BillingAccountOwnerType = receipt.BillingAccountOwnerType,
                Number = receipt.PublicNumber,
                Description = receipt.Description,
                PaymentTransactionId = receipt.PaymentTransactionId,
                ProviderReference = receipt.ProviderReference,
                Issuer = new DocumentPartyReadModel(
                    receipt.Issuer.Name,
                    receipt.Issuer.AddressLine1,
                    receipt.Issuer.AddressLine2,
                    receipt.Issuer.City,
                    receipt.Issuer.Region,
                    receipt.Issuer.PostalCode,
                    receipt.Issuer.CountryCode,
                    receipt.Issuer.Email,
                    receipt.Issuer.Phone,
                    receipt.Issuer.TaxIdentifier),
                Recipient = new DocumentPartyReadModel(
                    receipt.Recipient.Name,
                    receipt.Recipient.AddressLine1,
                    receipt.Recipient.AddressLine2,
                    receipt.Recipient.City,
                    receipt.Recipient.Region,
                    receipt.Recipient.PostalCode,
                    receipt.Recipient.CountryCode,
                    receipt.Recipient.Email,
                    receipt.Recipient.Phone,
                    receipt.Recipient.TaxIdentifier),
                CurrencyCode = receipt.CurrencyCode,
                CurrencyDecimalPlaces = receipt.CurrencyDecimalPlaces,
                AmountReceived = receipt.AmountReceived,
                IssuedAtUtc = receipt.IssuedAtUtc,
                VerifiedPaymentAtUtc = receipt.VerifiedPaymentAtUtc,
                DocumentVersion = receipt.DocumentVersion
            })
            .ToListAsync(cancellationToken);

    private async Task<(IReadOnlyList<ReceiptListItemReadModel> Items, IReadOnlyDictionary<Guid, SettledInvoiceRow> Invoices)> BuildReceiptItemsAsync(
        IReadOnlyList<ReceiptRow> rows,
        CancellationToken cancellationToken)
    {
        var paymentIds = rows.Select(row => row.PaymentTransactionId).Distinct().ToArray();
        var tenantIds = rows.Select(row => row.TenantId).Distinct().ToArray();
        var payments = await LoadPaymentsAsync(paymentIds, cancellationToken);
        var settledInvoices = await dbContext.Invoices.AsNoTracking()
            .Where(invoice =>
                tenantIds.Contains(invoice.TenantId) &&
                invoice.SettlementPaymentTransactionId != null &&
                paymentIds.Contains(invoice.SettlementPaymentTransactionId.Value) &&
                invoice.PublicNumber != null)
            .Select(invoice => new SettledInvoiceRow
            {
                Id = invoice.Id,
                TenantId = invoice.TenantId,
                Number = invoice.PublicNumber!,
                SettlementPaymentTransactionId = invoice.SettlementPaymentTransactionId!.Value,
                Subtotal = invoice.Subtotal,
                TotalDiscount = invoice.TotalDiscount,
                TaxAmount = invoice.TaxAmount,
                GrandTotal = invoice.GrandTotal
            })
            .ToListAsync(cancellationToken);
        var purchases = await LoadPurchasesAsync(purchase => paymentIds.Contains(purchase.PaymentTransactionId), cancellationToken);
        var renewalAttempts = await dbContext.SubscriptionRenewalAttempts.AsNoTracking()
            .Where(attempt => attempt.PaymentTransactionId != null && paymentIds.Contains(attempt.PaymentTransactionId.Value))
            .Select(attempt => new { PaymentTransactionId = attempt.PaymentTransactionId!.Value, attempt.RenewalId })
            .ToListAsync(cancellationToken);
        var renewals = await LoadRenewalsAsync(renewalAttempts.Select(attempt => attempt.RenewalId).Distinct().ToArray(), cancellationToken);
        var walletCredits = await (
                from walletTransaction in dbContext.WalletTransactions.AsNoTracking()
                join wallet in dbContext.Wallets.AsNoTracking() on walletTransaction.WalletId equals wallet.Id
                where paymentIds.Contains(walletTransaction.PaymentTransactionId) &&
                    walletTransaction.TransactionCategory == WalletTransactionCategory.WalletFunding
                select new { walletTransaction.Id, walletTransaction.PaymentTransactionId, wallet.TenantId })
            .ToListAsync(cancellationToken);
        var periods = await LoadPeriodsAsync(paymentIds, cancellationToken);

        var items = new List<ReceiptListItemReadModel>(rows.Count);
        var invoicesById = new Dictionary<Guid, SettledInvoiceRow>();
        foreach (var row in rows)
        {
            var payment = payments.GetValueOrDefault(row.PaymentTransactionId);
            if (payment is null || payment.TenantId != row.TenantId)
            {
                // A receipt's payment is a required, same-tenant foreign key; a missing row means the receipt is not readable.
                continue;
            }

            var invoice = settledInvoices.FirstOrDefault(candidate =>
                candidate.TenantId == row.TenantId && candidate.SettlementPaymentTransactionId == row.PaymentTransactionId);
            if (invoice is not null)
            {
                invoicesById[invoice.Id] = invoice;
            }

            var purchase = purchases.Values.FirstOrDefault(candidate =>
                candidate.TenantId == row.TenantId && candidate.PaymentTransactionId == row.PaymentTransactionId);
            var renewalId = renewalAttempts.FirstOrDefault(attempt => attempt.PaymentTransactionId == row.PaymentTransactionId)?.RenewalId;
            var renewal = renewalId.HasValue && renewals.TryGetValue(renewalId.Value, out var candidateRenewal) &&
                candidateRenewal.TenantId == row.TenantId
                    ? candidateRenewal
                    : null;
            var period = periods.GetValueOrDefault(row.PaymentTransactionId);
            ReceiptSource source;
            FinancialDocumentSubscriptionReadModel? subscription = null;
            Guid? walletTransactionId = null;
            if (payment.Intent == PaymentIntent.WalletTopUp)
            {
                source = ReceiptSource.WalletTopUp;
                walletTransactionId = walletCredits.FirstOrDefault(credit =>
                    credit.PaymentTransactionId == row.PaymentTransactionId && credit.TenantId == row.TenantId)?.Id;
            }
            else if (renewal is not null)
            {
                source = ReceiptSource.SubscriptionRenewal;
                subscription = new FinancialDocumentSubscriptionReadModel(
                    renewal.SubscriptionId,
                    null,
                    renewal.Id,
                    renewal.PlanCode,
                    renewal.PlanName,
                    renewal.BillingInterval,
                    renewal.TargetPeriodStartUtc,
                    renewal.TargetPeriodEndUtc);
            }
            else
            {
                source = ReceiptSource.SubscriptionPurchase;
                if (purchase is not null)
                {
                    subscription = new FinancialDocumentSubscriptionReadModel(
                        purchase.SubscriptionId,
                        purchase.Id,
                        null,
                        purchase.PlanCode,
                        purchase.PlanName,
                        purchase.BillingInterval,
                        period?.StartUtc,
                        period?.EndUtc);
                }
            }

            items.Add(new ReceiptListItemReadModel(
                row.Id,
                row.TenantId,
                row.BillingAccountId,
                row.BillingAccountOwnerType,
                row.Number,
                source,
                row.Description,
                row.Recipient.Name,
                row.Recipient.Email,
                row.CurrencyCode,
                row.CurrencyDecimalPlaces,
                row.AmountReceived,
                row.IssuedAtUtc,
                row.VerifiedPaymentAtUtc,
                payment.ToReadModel() with { ProviderReference = row.ProviderReference ?? payment.ProviderReference },
                invoice is null ? null : new FinancialDocumentReferenceReadModel(invoice.Id, invoice.Number),
                subscription,
                walletTransactionId));
        }

        return (items, invoicesById);
    }

    private async Task<IReadOnlyDictionary<Guid, IReadOnlyList<InvoiceLineReadModel>>> LoadLinesAsync(
        Guid[] invoiceIds,
        CancellationToken cancellationToken)
    {
        var lines = await dbContext.InvoiceLines.AsNoTracking()
            .Where(line => invoiceIds.Contains(line.InvoiceId))
            .OrderBy(line => line.InvoiceId)
            .ThenBy(line => line.Sequence)
            .Select(line => new
            {
                line.InvoiceId,
                Line = new InvoiceLineReadModel(
                    line.Sequence,
                    line.Description,
                    line.Quantity,
                    line.UnitAmount,
                    line.Discount,
                    line.Subtotal,
                    line.Tax.PolicyType,
                    line.Tax.Code,
                    line.Tax.PercentageRate,
                    line.TaxAmount,
                    line.Total)
            })
            .ToListAsync(cancellationToken);
        return lines
            .GroupBy(line => line.InvoiceId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<InvoiceLineReadModel>)group.Select(line => line.Line).ToArray());
    }

    private async Task<IReadOnlyDictionary<Guid, PurchaseRow>> LoadPurchasesAsync(
        Expression<Func<Domain.Subscriptions.Entities.SubscriptionPurchase, bool>> predicate,
        CancellationToken cancellationToken) =>
        await dbContext.SubscriptionPurchases.AsNoTracking()
            .Where(predicate)
            .Select(purchase => new PurchaseRow
            {
                Id = purchase.Id,
                TenantId = purchase.TenantId,
                SubscriptionId = purchase.SubscriptionId,
                PlanCode = purchase.PlanCode,
                PlanName = purchase.PlanName,
                BillingInterval = purchase.BillingInterval,
                PaymentTransactionId = purchase.PaymentTransactionId
            })
            .ToDictionaryAsync(purchase => purchase.Id, cancellationToken);

    private async Task<IReadOnlyDictionary<Guid, RenewalRow>> LoadRenewalsAsync(
        Guid[] renewalIds,
        CancellationToken cancellationToken)
    {
        if (renewalIds.Length == 0)
        {
            return new Dictionary<Guid, RenewalRow>();
        }

        return await dbContext.SubscriptionRenewals.AsNoTracking()
            .Where(renewal => renewalIds.Contains(renewal.Id))
            .Select(renewal => new RenewalRow
            {
                Id = renewal.Id,
                TenantId = renewal.TenantId,
                SubscriptionId = renewal.SubscriptionId,
                PlanCode = renewal.PlanCode,
                PlanName = renewal.PlanName,
                BillingInterval = renewal.BillingInterval,
                TargetPeriodStartUtc = renewal.TargetPeriodStartUtc,
                TargetPeriodEndUtc = renewal.TargetPeriodEndUtc,
                Status = renewal.Status,
                NextRetryAtUtc = renewal.NextRetryAtUtc,
                CollectionDeadlineUtc = renewal.CollectionDeadlineUtc,
                HasUnresolvedAttempt = dbContext.SubscriptionRenewalAttempts.Any(attempt =>
                    attempt.RenewalId == renewal.Id &&
                    (attempt.Status == SubscriptionRenewalAttemptStatus.Pending ||
                        attempt.Status == SubscriptionRenewalAttemptStatus.Submitted ||
                        attempt.Status == SubscriptionRenewalAttemptStatus.Unknown)),
                HasSucceededAttempt = dbContext.SubscriptionRenewalAttempts.Any(attempt =>
                    attempt.RenewalId == renewal.Id && attempt.Status == SubscriptionRenewalAttemptStatus.Succeeded)
            })
            .ToDictionaryAsync(renewal => renewal.Id, cancellationToken);
    }

    private async Task<IReadOnlyList<ReceiptReferenceRow>> LoadReceiptReferencesAsync(
        Guid[] tenantIds,
        Guid[] paymentIds,
        CancellationToken cancellationToken)
    {
        if (paymentIds.Length == 0)
        {
            return [];
        }

        return await dbContext.Receipts.AsNoTracking()
            .Where(receipt =>
                tenantIds.Contains(receipt.TenantId) &&
                paymentIds.Contains(receipt.PaymentTransactionId) &&
                receipt.IssuancePurpose == ReceiptIssuancePurpose.OriginalVerifiedPayment)
            .Select(receipt => new ReceiptReferenceRow
            {
                Id = receipt.Id,
                TenantId = receipt.TenantId,
                PaymentTransactionId = receipt.PaymentTransactionId,
                Number = receipt.PublicNumber
            })
            .ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyDictionary<Guid, PeriodRow>> LoadPeriodsAsync(
        Guid[] paymentIds,
        CancellationToken cancellationToken)
    {
        if (paymentIds.Length == 0)
        {
            return new Dictionary<Guid, PeriodRow>();
        }

        var periods = await dbContext.SubscriptionPeriods.AsNoTracking()
            .Where(period => period.PaymentTransactionId != null && paymentIds.Contains(period.PaymentTransactionId.Value))
            .Select(period => new PeriodRow
            {
                PaymentTransactionId = period.PaymentTransactionId!.Value,
                StartUtc = period.PeriodStartUtc,
                EndUtc = period.PeriodEndUtc
            })
            .ToListAsync(cancellationToken);
        return periods
            .GroupBy(period => period.PaymentTransactionId)
            .ToDictionary(group => group.Key, group => group.OrderBy(period => period.StartUtc).First());
    }

    private async Task<IReadOnlyDictionary<Guid, PaymentRow>> LoadPaymentsAsync(
        Guid[] paymentIds,
        CancellationToken cancellationToken)
    {
        if (paymentIds.Length == 0)
        {
            return new Dictionary<Guid, PaymentRow>();
        }

        return await (
                from payment in dbContext.PaymentTransactions.AsNoTracking()
                join provider in dbContext.PaymentProviders.AsNoTracking()
                    on payment.PaymentProviderId equals provider.Id into providers
                from provider in providers.DefaultIfEmpty()
                where paymentIds.Contains(payment.Id)
                select new PaymentRow
                {
                    Id = payment.Id,
                    TenantId = payment.TenantId,
                    Intent = payment.PaymentIntent,
                    ProviderName = provider == null ? null : provider.ProviderName,
                    MethodType = payment.PaymentMethodType,
                    MerchantReference = payment.MerchantReference,
                    ProviderReference = payment.ProviderReference,
                    CompletedAtUtc = payment.CompletedAtUtc
                })
            .ToDictionaryAsync(payment => payment.Id, cancellationToken);
    }

    private sealed class InvoiceRow
    {
        public Guid Id { get; init; }
        public Guid TenantId { get; init; }
        public Guid BillingAccountId { get; init; }
        public BillingAccountOwnerType BillingAccountOwnerType { get; init; }
        public string? Number { get; init; }
        public InvoiceStatus Status { get; init; }
        public FinancialDocumentSourceType SourceType { get; init; }
        public Guid? SubscriptionPurchaseId { get; init; }
        public Guid? SubscriptionRenewalId { get; init; }
        public Guid? SourcePaymentTransactionId { get; init; }
        public Guid? SettlementPaymentTransactionId { get; init; }
        public DocumentPartyReadModel? Issuer { get; init; }
        public DocumentPartyReadModel? Recipient { get; init; }
        public string CurrencyCode { get; init; } = string.Empty;
        public byte CurrencyDecimalPlaces { get; init; }
        public decimal Subtotal { get; init; }
        public decimal TotalDiscount { get; init; }
        public decimal TaxAmount { get; init; }
        public decimal GrandTotal { get; init; }
        public DateTimeOffset? IssuedAtUtc { get; init; }
        public DateTimeOffset? DueAtUtc { get; init; }
        public DateTimeOffset? PaidAtUtc { get; init; }
        public DateTimeOffset? VoidedAtUtc { get; init; }
        public string? VoidReason { get; init; }
        public string? VoidedBy { get; init; }
        public DateTimeOffset? LastStatusTransitionAtUtc { get; init; }
        public DateTimeOffset CreatedAtUtc { get; init; }
        public int DocumentVersion { get; init; }
    }

    private sealed class ReceiptRow
    {
        public Guid Id { get; init; }
        public Guid TenantId { get; init; }
        public Guid BillingAccountId { get; init; }
        public BillingAccountOwnerType BillingAccountOwnerType { get; init; }
        public string Number { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public Guid PaymentTransactionId { get; init; }
        public string? ProviderReference { get; init; }
        public DocumentPartyReadModel Issuer { get; init; } = null!;
        public DocumentPartyReadModel Recipient { get; init; } = null!;
        public string CurrencyCode { get; init; } = string.Empty;
        public byte CurrencyDecimalPlaces { get; init; }
        public decimal AmountReceived { get; init; }
        public DateTimeOffset IssuedAtUtc { get; init; }
        public DateTimeOffset VerifiedPaymentAtUtc { get; init; }
        public int DocumentVersion { get; init; }
    }

    private sealed class SettledInvoiceRow
    {
        public Guid Id { get; init; }
        public Guid TenantId { get; init; }
        public string Number { get; init; } = string.Empty;
        public Guid SettlementPaymentTransactionId { get; init; }
        public decimal Subtotal { get; init; }
        public decimal TotalDiscount { get; init; }
        public decimal TaxAmount { get; init; }
        public decimal GrandTotal { get; init; }
    }

    private sealed class PurchaseRow
    {
        public Guid Id { get; init; }
        public Guid TenantId { get; init; }
        public Guid SubscriptionId { get; init; }
        public string PlanCode { get; init; } = string.Empty;
        public string? PlanName { get; init; }
        public BillingInterval BillingInterval { get; init; }
        public Guid PaymentTransactionId { get; init; }
    }

    private sealed class RenewalRow
    {
        public Guid Id { get; init; }
        public Guid TenantId { get; init; }
        public Guid SubscriptionId { get; init; }
        public string? PlanCode { get; init; }
        public string? PlanName { get; init; }
        public BillingInterval BillingInterval { get; init; }
        public DateTimeOffset TargetPeriodStartUtc { get; init; }
        public DateTimeOffset TargetPeriodEndUtc { get; init; }
        public SubscriptionRenewalStatus Status { get; init; }
        public DateTimeOffset? NextRetryAtUtc { get; init; }
        public DateTimeOffset? CollectionDeadlineUtc { get; init; }
        public bool HasUnresolvedAttempt { get; init; }
        public bool HasSucceededAttempt { get; init; }
    }

    private sealed class ReceiptReferenceRow
    {
        public Guid Id { get; init; }
        public Guid TenantId { get; init; }
        public Guid PaymentTransactionId { get; init; }
        public string Number { get; init; } = string.Empty;
    }

    private sealed class PeriodRow
    {
        public Guid PaymentTransactionId { get; init; }
        public DateTimeOffset StartUtc { get; init; }
        public DateTimeOffset EndUtc { get; init; }
    }

    private sealed class PaymentRow
    {
        public Guid Id { get; init; }
        public Guid TenantId { get; init; }
        public PaymentIntent Intent { get; init; }
        public string? ProviderName { get; init; }
        public PaymentMethodType MethodType { get; init; }
        public string MerchantReference { get; init; } = string.Empty;
        public string? ProviderReference { get; init; }
        public DateTimeOffset? CompletedAtUtc { get; init; }

        public FinancialDocumentPaymentReadModel ToReadModel() =>
            new(Id, ProviderName, MethodType, MerchantReference, ProviderReference, CompletedAtUtc);
    }
}
