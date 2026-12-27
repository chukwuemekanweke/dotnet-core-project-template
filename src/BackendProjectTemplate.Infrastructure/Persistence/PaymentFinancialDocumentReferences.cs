using BackendProjectTemplate.Domain.FinancialDocuments;
using Microsoft.EntityFrameworkCore;

namespace BackendProjectTemplate.Infrastructure.Persistence;

/// <summary>
/// Resolves the issued invoice and receipt that document each payment, for enriching existing payment responses. It
/// reads only issued documents of the given tenant with a fixed number of batched queries, never derives numbers from
/// payment references and never creates documents. A payment whose documents are not issued yet has no references:
/// issuance is asynchronous, so null is a valid temporary state.
/// </summary>
internal static class PaymentFinancialDocumentReferences
{
    public static async Task<IReadOnlyDictionary<Guid, References>> ForPaymentsAsync(
        AppReadDbContext dbContext,
        Guid tenantId,
        IReadOnlyCollection<Guid> paymentIds,
        CancellationToken cancellationToken)
    {
        if (paymentIds.Count == 0)
        {
            return new Dictionary<Guid, References>();
        }

        var ids = paymentIds.Distinct().ToArray();

        // A purchase invoice is bound to its purchase's payment; a renewal invoice to the renewal its attempts belong to.
        var purchaseInvoices = await (
                from purchase in dbContext.SubscriptionPurchases.AsNoTracking()
                join invoice in dbContext.Invoices.AsNoTracking()
                    on new { purchase.TenantId, PurchaseId = (Guid?)purchase.Id }
                    equals new { invoice.TenantId, PurchaseId = invoice.SubscriptionPurchaseId }
                where ids.Contains(purchase.PaymentTransactionId) &&
                    purchase.TenantId == tenantId &&
                    invoice.PublicNumber != null
                select new { PaymentId = purchase.PaymentTransactionId, invoice.Id, Number = invoice.PublicNumber! })
            .ToListAsync(cancellationToken);
        var renewalInvoices = await (
                from attempt in dbContext.SubscriptionRenewalAttempts.AsNoTracking()
                join invoice in dbContext.Invoices.AsNoTracking() on (Guid?)attempt.RenewalId equals invoice.SubscriptionRenewalId
                where attempt.PaymentTransactionId != null &&
                    ids.Contains(attempt.PaymentTransactionId.Value) &&
                    invoice.TenantId == tenantId &&
                    invoice.PublicNumber != null
                select new { PaymentId = attempt.PaymentTransactionId!.Value, invoice.Id, Number = invoice.PublicNumber! })
            .ToListAsync(cancellationToken);
        var receipts = await dbContext.Receipts.AsNoTracking()
            .Where(receipt =>
                receipt.TenantId == tenantId &&
                receipt.IssuancePurpose == ReceiptIssuancePurpose.OriginalVerifiedPayment &&
                ids.Contains(receipt.PaymentTransactionId))
            .Select(receipt => new { PaymentId = receipt.PaymentTransactionId, receipt.Id, Number = receipt.PublicNumber })
            .ToListAsync(cancellationToken);

        var invoices = purchaseInvoices.Concat(renewalInvoices)
            .GroupBy(invoice => invoice.PaymentId)
            .ToDictionary(
                group => group.Key,
                group => RequireOneReference(
                    group.Key,
                    "invoice",
                    group.Select(item => new DocumentReference(item.Id, item.Number))));
        var receiptsByPayment = receipts
            .GroupBy(receipt => receipt.PaymentId)
            .ToDictionary(
                group => group.Key,
                group => RequireOneReference(
                    group.Key,
                    "receipt",
                    group.Select(item => new DocumentReference(item.Id, item.Number))));
        return ids.ToDictionary(
            id => id,
            id =>
            {
                var invoice = invoices.GetValueOrDefault(id);
                var receipt = receiptsByPayment.GetValueOrDefault(id);
                return new References(invoice?.Id, invoice?.Number, receipt?.Id, receipt?.Number);
            });
    }

    private static DocumentReference RequireOneReference(
        Guid paymentId,
        string documentType,
        IEnumerable<DocumentReference> references)
    {
        var distinct = references.Distinct().ToArray();
        return distinct.Length == 1
            ? distinct[0]
            : throw new InvalidOperationException(
                $"Payment '{paymentId}' has conflicting issued {documentType} references.");
    }

    private sealed record DocumentReference(Guid Id, string Number);

    public sealed record References(Guid? InvoiceId, string? InvoiceNumber, Guid? ReceiptId, string? ReceiptNumber)
    {
        public static References None { get; } = new(null, null, null, null);
    }
}
