using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BackendProjectTemplate.Infrastructure.Persistence.Interceptors;

internal sealed class FinancialDocumentImmutabilityInterceptor : SaveChangesInterceptor
{
    private static readonly HashSet<string> AllowedIssuedInvoiceProperties =
    [
        nameof(Invoice.Status),
        nameof(Invoice.SettlementPaymentTransactionId),
        nameof(Invoice.PaidAtUtc),
        nameof(Invoice.VoidedAtUtc),
        nameof(Invoice.VoidReason),
        nameof(Invoice.VoidedBy),
        nameof(Invoice.LastStatusTransitionAtUtc),
        nameof(Invoice.UpdatedAtUtc),
        nameof(Invoice.UpdatedBy),
        nameof(Invoice.RowVersion)
    ];

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        Validate(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Validate(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void Validate(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<Receipt>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new FinancialDocumentImmutabilityException($"Receipt '{entry.Entity.Id}' is immutable after issuance.");
            }
        }

        foreach (var entry in context.ChangeTracker.Entries<Invoice>())
        {
            var originalStatus = entry.State == EntityState.Added
                ? InvoiceStatus.Draft
                : entry.Property(invoice => invoice.Status).OriginalValue;
            if (entry.State == EntityState.Deleted && originalStatus != InvoiceStatus.Draft)
            {
                throw new FinancialDocumentImmutabilityException($"Issued invoice '{entry.Entity.Id}' cannot be deleted.");
            }

            if (entry.State == EntityState.Modified && originalStatus != InvoiceStatus.Draft)
            {
                var forbidden = entry.Properties
                    .Where(property => property.IsModified && !AllowedIssuedInvoiceProperties.Contains(property.Metadata.Name))
                    .Select(property => property.Metadata.Name)
                    .ToArray();
                if (forbidden.Length > 0)
                {
                    throw new FinancialDocumentImmutabilityException(
                        $"Issued invoice '{entry.Entity.Id}' has immutable changes: {string.Join(", ", forbidden)}.");
                }
            }
        }

        foreach (var entry in context.ChangeTracker.Entries<InvoiceLine>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var invoiceEntry = FindInvoiceEntry(context.ChangeTracker, entry);
            if (invoiceEntry is not null &&
                invoiceEntry.State != EntityState.Added &&
                invoiceEntry.Property(invoice => invoice.Status).OriginalValue != InvoiceStatus.Draft)
            {
                throw new FinancialDocumentImmutabilityException(
                    $"Lines on issued invoice '{invoiceEntry.Entity.Id}' are immutable.");
            }
        }
    }

    private static EntityEntry<Invoice>? FindInvoiceEntry(ChangeTracker changeTracker, EntityEntry<InvoiceLine> lineEntry) =>
        changeTracker.Entries<Invoice>().SingleOrDefault(invoice => invoice.Entity.Id == lineEntry.Entity.InvoiceId);
}
