using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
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

    private static readonly HashSet<string> AuditOnlyInvoiceProperties =
    [
        nameof(Invoice.UpdatedAtUtc),
        nameof(Invoice.UpdatedBy),
        nameof(Invoice.RowVersion)
    ];

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is { } context)
        {
            ValidateRootsAndOwnedValues(context);
            var persistedStatuses = LoadPersistedStatuses(context);
            ValidateLines(context, persistedStatuses);
            ValidateTaxSnapshots(context, persistedStatuses);
        }

        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context)
        {
            ValidateRootsAndOwnedValues(context);
            var persistedStatuses = await LoadPersistedStatusesAsync(context, cancellationToken);
            ValidateLines(context, persistedStatuses);
            ValidateTaxSnapshots(context, persistedStatuses);
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void ValidateRootsAndOwnedValues(DbContext context)
    {
        foreach (var entry in context.ChangeTracker.Entries<Receipt>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new FinancialDocumentImmutabilityException($"Receipt '{entry.Entity.Id}' is immutable after issuance.");
            }
        }

        foreach (var entry in context.ChangeTracker.Entries<Invoice>())
        {
            ValidateInvoice(entry);
        }

        foreach (var entry in context.ChangeTracker.Entries<DocumentPartySnapshot>())
        {
            if (entry.State is not (EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var principal = FindPrincipalEntry(context.ChangeTracker, entry);
            if (principal?.Entity is Receipt && principal.State != EntityState.Added)
            {
                throw new FinancialDocumentImmutabilityException("Receipt party snapshots are immutable after issuance.");
            }

            if (principal is not null && principal.Entity is Invoice invoice &&
                principal.State != EntityState.Added &&
                principal.Property(nameof(Invoice.Status)).OriginalValue is InvoiceStatus status &&
                status != InvoiceStatus.Draft)
            {
                throw new FinancialDocumentImmutabilityException(
                    $"Party snapshots on issued invoice '{invoice.Id}' are immutable.");
            }
        }
    }

    private static void ValidateInvoice(EntityEntry<Invoice> entry)
    {
        if (entry.State is not (EntityState.Modified or EntityState.Deleted))
        {
            return;
        }

        var originalStatus = entry.Property(invoice => invoice.Status).OriginalValue;
        if (entry.State == EntityState.Deleted || entry.Property(invoice => invoice.IsDeleted).IsModified)
        {
            if (originalStatus != InvoiceStatus.Draft)
            {
                throw new FinancialDocumentImmutabilityException($"Issued invoice '{entry.Entity.Id}' cannot be deleted.");
            }

            return;
        }

        if (originalStatus != InvoiceStatus.Draft)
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

        var changedLifecycleProperties = entry.Properties
            .Where(property => property.IsModified && !AuditOnlyInvoiceProperties.Contains(property.Metadata.Name))
            .Select(property => property.Metadata.Name)
            .ToArray();
        if (changedLifecycleProperties.Length == 0)
        {
            return;
        }

        var statusProperty = entry.Property(invoice => invoice.Status);
        if (originalStatus == InvoiceStatus.Draft && !statusProperty.IsModified)
        {
            return;
        }

        if (!statusProperty.IsModified || !IsAllowedTransition(originalStatus, statusProperty.CurrentValue))
        {
            throw new FinancialDocumentImmutabilityException(
                $"Invoice '{entry.Entity.Id}' has an invalid direct lifecycle change from '{originalStatus}' to '{statusProperty.CurrentValue}'.");
        }
    }

    private static bool IsAllowedTransition(InvoiceStatus original, InvoiceStatus current) =>
        (original, current) switch
        {
            (InvoiceStatus.Draft, InvoiceStatus.Issued or InvoiceStatus.Void) => true,
            (InvoiceStatus.Issued, InvoiceStatus.Paid or InvoiceStatus.Overdue or InvoiceStatus.Void) => true,
            (InvoiceStatus.Overdue, InvoiceStatus.Paid or InvoiceStatus.Void) => true,
            _ => false
        };

    private static Dictionary<Guid, InvoiceStatus> LoadPersistedStatuses(DbContext context)
    {
        var invoiceIds = GetUntrackedParentIds(context);
        return invoiceIds.Count == 0
            ? []
            : context.Set<Invoice>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(invoice => invoiceIds.Contains(invoice.Id))
                .ToDictionary(invoice => invoice.Id, invoice => invoice.Status);
    }

    private static async Task<Dictionary<Guid, InvoiceStatus>> LoadPersistedStatusesAsync(
        DbContext context,
        CancellationToken cancellationToken)
    {
        var invoiceIds = GetUntrackedParentIds(context);
        return invoiceIds.Count == 0
            ? []
            : await context.Set<Invoice>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(invoice => invoiceIds.Contains(invoice.Id))
                .ToDictionaryAsync(invoice => invoice.Id, invoice => invoice.Status, cancellationToken);
    }

    private static HashSet<Guid> GetUntrackedParentIds(DbContext context)
    {
        var trackedInvoiceIds = context.ChangeTracker.Entries<Invoice>().Select(entry => entry.Entity.Id).ToHashSet();
        var invoiceIds = context.ChangeTracker.Entries<InvoiceLine>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(entry => entry.Entity.InvoiceId)
            .Where(invoiceId => invoiceId != Guid.Empty && !trackedInvoiceIds.Contains(invoiceId))
            .ToHashSet();
        foreach (var taxEntry in context.ChangeTracker.Entries<TaxSnapshot>()
                     .Where(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            if (FindPrincipalEntry(context.ChangeTracker, taxEntry)?.Entity is InvoiceLine line &&
                line.InvoiceId != Guid.Empty &&
                !trackedInvoiceIds.Contains(line.InvoiceId))
            {
                invoiceIds.Add(line.InvoiceId);
            }
        }

        return invoiceIds;
    }

    private static void ValidateLines(DbContext context, IReadOnlyDictionary<Guid, InvoiceStatus> persistedStatuses)
    {
        foreach (var entry in context.ChangeTracker.Entries<InvoiceLine>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var invoiceEntry = context.ChangeTracker.Entries<Invoice>()
                .SingleOrDefault(invoice => invoice.Entity.Id == entry.Entity.InvoiceId);
            var originalStatus = invoiceEntry is null
                ? persistedStatuses.GetValueOrDefault(entry.Entity.InvoiceId, InvoiceStatus.Draft)
                : invoiceEntry.State == EntityState.Added
                    ? InvoiceStatus.Draft
                    : invoiceEntry.Property(invoice => invoice.Status).OriginalValue;
            if (originalStatus != InvoiceStatus.Draft)
            {
                throw new FinancialDocumentImmutabilityException(
                    $"Lines on issued invoice '{entry.Entity.InvoiceId}' are immutable.");
            }
        }
    }

    private static void ValidateTaxSnapshots(
        DbContext context,
        IReadOnlyDictionary<Guid, InvoiceStatus> persistedStatuses)
    {
        foreach (var entry in context.ChangeTracker.Entries<TaxSnapshot>())
        {
            if (entry.State is not (EntityState.Modified or EntityState.Deleted) ||
                FindPrincipalEntry(context.ChangeTracker, entry)?.Entity is not InvoiceLine line)
            {
                continue;
            }

            var invoiceEntry = context.ChangeTracker.Entries<Invoice>()
                .SingleOrDefault(invoice => invoice.Entity.Id == line.InvoiceId);
            var originalStatus = invoiceEntry is null
                ? persistedStatuses.GetValueOrDefault(line.InvoiceId, InvoiceStatus.Draft)
                : invoiceEntry.State == EntityState.Added
                    ? InvoiceStatus.Draft
                    : invoiceEntry.Property(invoice => invoice.Status).OriginalValue;
            if (originalStatus != InvoiceStatus.Draft)
            {
                throw new FinancialDocumentImmutabilityException(
                    $"Tax snapshots on issued invoice '{line.InvoiceId}' are immutable.");
            }
        }
    }

    private static EntityEntry? FindPrincipalEntry(ChangeTracker changeTracker, EntityEntry dependentEntry)
    {
        var ownership = dependentEntry.Metadata.FindOwnership();
        if (ownership is null)
        {
            return null;
        }

        var foreignKeyValues = ownership.Properties
            .Select(property => dependentEntry.Property(property.Name).CurrentValue)
            .ToArray();
        return changeTracker.Entries().SingleOrDefault(candidate =>
            candidate.Metadata == ownership.PrincipalEntityType &&
            ownership.PrincipalKey.Properties
                .Select(property => candidate.Property(property.Name).CurrentValue)
                .SequenceEqual(foreignKeyValues));
    }
}
