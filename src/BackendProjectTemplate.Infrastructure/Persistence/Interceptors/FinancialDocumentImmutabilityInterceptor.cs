using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BackendProjectTemplate.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Application-side guard for financial documents on every SaveChanges. Decisions use the committed database row,
/// not tracked original values, so detached or forged entities cannot claim an earlier state. Covers Added,
/// Modified and Deleted roots, owned party/tax snapshots and lines. The PostgreSQL integrity triggers enforce the
/// same rules (plus settlement evidence and line totals) for writes that bypass this interceptor.
/// </summary>
internal sealed class FinancialDocumentImmutabilityInterceptor : SaveChangesInterceptor
{
    private static readonly HashSet<string> IdentityProperties =
    [
        nameof(Invoice.Id),
        nameof(Invoice.TenantId),
        nameof(Invoice.BillingAccountId),
        nameof(Invoice.BillingAccountOwnerType),
        nameof(Invoice.SourceType),
        nameof(Invoice.SubscriptionPurchaseId),
        nameof(Invoice.SubscriptionRenewalId),
        nameof(Invoice.SourcePaymentTransactionId),
        nameof(Invoice.ExternalSourceId),
        nameof(Invoice.CurrencyId),
        nameof(Invoice.CurrencyCode),
        nameof(Invoice.CurrencyMinorUnitExponent),
        nameof(Invoice.DocumentVersion),
        nameof(Invoice.MonetaryRepresentationVersion),
        nameof(Invoice.CreatedAtUtc),
        nameof(Invoice.CreatedBy)
    ];

    private static readonly HashSet<string> IssuanceProperties =
    [
        nameof(Invoice.PublicNumber),
        nameof(Invoice.NumberSeries),
        nameof(Invoice.NumberSequence),
        nameof(Invoice.IssuedAtUtc),
        nameof(Invoice.DueAtUtc)
    ];

    private static readonly HashSet<string> TransitionProperties =
    [
        nameof(Invoice.Status),
        nameof(Invoice.SettlementPaymentTransactionId),
        nameof(Invoice.PaidAtUtc),
        nameof(Invoice.VoidedAtUtc),
        nameof(Invoice.VoidReason),
        nameof(Invoice.VoidedBy),
        nameof(Invoice.LastStatusTransitionAtUtc)
    ];

    private static readonly HashSet<string> TechnicalProperties =
    [
        nameof(Invoice.UpdatedAtUtc),
        nameof(Invoice.UpdatedBy),
        nameof(Invoice.RowVersion),
        nameof(Invoice.IsDeleted),
        nameof(Invoice.DeletedAtUtc),
        nameof(Invoice.DeletedBy)
    ];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context)
        {
            var plan = ValidationPlan.Create(context);
            plan.Validate(LoadInvoices(context, plan.InvoiceIds), LoadLineParents(context, plan.LineIds));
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
            var plan = ValidationPlan.Create(context);
            plan.Validate(
                await LoadInvoicesAsync(context, plan.InvoiceIds, cancellationToken),
                await LoadLineParentsAsync(context, plan.LineIds, cancellationToken));
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static Dictionary<Guid, Invoice> LoadInvoices(DbContext context, IReadOnlyCollection<Guid> ids) =>
        ids.Count == 0
            ? []
            : context.Set<Invoice>().IgnoreQueryFilters().AsNoTracking()
                .Where(invoice => ids.Contains(invoice.Id))
                .ToDictionary(invoice => invoice.Id);

    private static async Task<Dictionary<Guid, Invoice>> LoadInvoicesAsync(
        DbContext context,
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await context.Set<Invoice>().IgnoreQueryFilters().AsNoTracking()
                .Where(invoice => ids.Contains(invoice.Id))
                .ToDictionaryAsync(invoice => invoice.Id, cancellationToken);

    private static Dictionary<Guid, Guid> LoadLineParents(DbContext context, IReadOnlyCollection<Guid> ids) =>
        ids.Count == 0
            ? []
            : context.Set<InvoiceLine>().IgnoreQueryFilters().AsNoTracking()
                .Where(line => ids.Contains(line.Id))
                .ToDictionary(line => line.Id, line => line.InvoiceId);

    private static async Task<Dictionary<Guid, Guid>> LoadLineParentsAsync(
        DbContext context,
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await context.Set<InvoiceLine>().IgnoreQueryFilters().AsNoTracking()
                .Where(line => ids.Contains(line.Id))
                .ToDictionaryAsync(line => line.Id, line => line.InvoiceId, cancellationToken);

    private static bool IsChanged(EntityState state) =>
        state is EntityState.Added or EntityState.Modified or EntityState.Deleted;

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

    private static object? PersistedValue(object persisted, PropertyEntry property) =>
        property.Metadata.PropertyInfo?.GetValue(persisted);

    private static bool Differs(object? left, object? right) => !Equals(left, right);

    private sealed class ValidationPlan
    {
        private readonly List<EntityEntry<Invoice>> _invoices = [];
        private readonly List<(EntityEntry Entry, Invoice Principal, bool IsIssuer)> _invoiceParties = [];
        private readonly List<EntityEntry<InvoiceLine>> _lines = [];
        private readonly List<(EntityEntry Entry, InvoiceLine Line, EntityState LineState)> _taxes = [];
        private readonly HashSet<Guid> _addedInvoiceIds = [];

        public HashSet<Guid> InvoiceIds { get; } = [];
        public HashSet<Guid> LineIds { get; } = [];

        public static ValidationPlan Create(DbContext context)
        {
            var plan = new ValidationPlan();
            var tracker = context.ChangeTracker;
            foreach (var entry in tracker.Entries<Receipt>())
            {
                if (entry.State is EntityState.Modified or EntityState.Deleted)
                {
                    throw new FinancialDocumentImmutabilityException($"Receipt '{entry.Entity.Id}' is immutable after issuance.");
                }
            }

            foreach (var entry in tracker.Entries<Invoice>().Where(entry => IsChanged(entry.State)))
            {
                if (entry.State == EntityState.Added)
                {
                    plan.ValidateNewInvoice(entry.Entity);
                    plan._addedInvoiceIds.Add(entry.Entity.Id);
                    continue;
                }

                plan._invoices.Add(entry);
                plan.InvoiceIds.Add(entry.Entity.Id);
            }

            foreach (var entry in tracker.Entries<DocumentPartySnapshot>().Where(entry => IsChanged(entry.State)))
            {
                var principal = FindPrincipalEntry(tracker, entry);
                if (principal?.Entity is Receipt && principal.State != EntityState.Added)
                {
                    throw new FinancialDocumentImmutabilityException("Receipt party snapshots are immutable after issuance.");
                }

                if (principal is { Entity: Invoice invoice } && principal.State != EntityState.Added)
                {
                    var isIssuer = entry.Metadata.FindOwnership()?.PrincipalToDependent?.Name == nameof(Invoice.Issuer);
                    plan._invoiceParties.Add((entry, invoice, isIssuer));
                    plan.InvoiceIds.Add(invoice.Id);
                }
            }

            foreach (var entry in tracker.Entries<InvoiceLine>().Where(entry => IsChanged(entry.State)))
            {
                plan._lines.Add(entry);
                plan.AddParent(entry.Entity.InvoiceId);
                if (entry.State != EntityState.Added)
                {
                    plan.LineIds.Add(entry.Entity.Id);
                }
            }

            foreach (var entry in tracker.Entries<TaxSnapshot>().Where(entry => IsChanged(entry.State)))
            {
                var principal = FindPrincipalEntry(tracker, entry);
                if (principal is { Entity: InvoiceLine line } && principal.State != EntityState.Added)
                {
                    plan._taxes.Add((entry, line, principal.State));
                    plan.AddParent(line.InvoiceId);
                    plan.LineIds.Add(line.Id);
                }
            }

            return plan;
        }

        public void Validate(IReadOnlyDictionary<Guid, Invoice> persisted, IReadOnlyDictionary<Guid, Guid> persistedLineParents)
        {
            foreach (var entry in _invoices)
            {
                if (persisted.TryGetValue(entry.Entity.Id, out var original))
                {
                    EnsureCurrentVersion(entry, original);
                    ValidateInvoice(entry, original);
                }
            }

            foreach (var (entry, invoice, isIssuer) in _invoiceParties)
            {
                if (persisted.TryGetValue(invoice.Id, out var original) && original.Status != InvoiceStatus.Draft)
                {
                    ValidateIssuedParty(entry, isIssuer ? original.Issuer : original.Recipient, invoice.Id);
                }
            }

            foreach (var entry in _lines)
            {
                EnsureDraftParent(entry.Entity.InvoiceId, persisted, "Lines");
                if (persistedLineParents.TryGetValue(entry.Entity.Id, out var persistedParent))
                {
                    EnsureDraftParent(persistedParent, persisted, "Lines");
                }
            }

            foreach (var (_, line, _) in _taxes)
            {
                EnsureDraftParent(line.InvoiceId, persisted, "Tax snapshots");
                if (persistedLineParents.TryGetValue(line.Id, out var persistedParent))
                {
                    EnsureDraftParent(persistedParent, persisted, "Tax snapshots");
                }
            }
        }

        private void AddParent(Guid invoiceId)
        {
            if (invoiceId != Guid.Empty && !_addedInvoiceIds.Contains(invoiceId))
            {
                InvoiceIds.Add(invoiceId);
            }
        }

        /// <summary>
        /// The rules compare against the committed row. When that row has moved on since the entity was loaded,
        /// the change was computed from stale state: report the conflict the database row-version check would
        /// report, so callers can reload and decide, instead of an immutability violation they cannot recover from.
        /// </summary>
        private static void EnsureCurrentVersion(EntityEntry<Invoice> entry, Invoice persisted)
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted &&
                entry.Property(invoice => invoice.RowVersion).OriginalValue != persisted.RowVersion)
            {
                throw new FinancialDocumentConcurrencyException(
                    $"Invoice '{entry.Entity.Id}' was changed by another operation. Reload it and retry.");
            }
        }

        private void EnsureDraftParent(Guid invoiceId, IReadOnlyDictionary<Guid, Invoice> persisted, string subject)
        {
            if (_addedInvoiceIds.Contains(invoiceId))
            {
                return;
            }

            if (persisted.TryGetValue(invoiceId, out var parent) && parent.Status != InvoiceStatus.Draft)
            {
                throw new FinancialDocumentImmutabilityException($"{subject} on issued invoice '{invoiceId}' are immutable.");
            }
        }

        private void ValidateNewInvoice(Invoice invoice)
        {
            if (invoice.Status != InvoiceStatus.Draft ||
                invoice.PublicNumber is not null ||
                invoice.SettlementPaymentTransactionId.HasValue ||
                invoice.LastStatusTransitionAtUtc.HasValue)
            {
                throw new FinancialDocumentImmutabilityException(
                    $"Invoice '{invoice.Id}' must be persisted as a draft before it is issued.");
            }
        }

        private static void ValidateIssuedParty(EntityEntry entry, DocumentPartySnapshot? original, Guid invoiceId)
        {
            var current = (DocumentPartySnapshot)entry.Entity;
            if (entry.State == EntityState.Deleted || original is null || !original.HasSameValues(current))
            {
                throw new FinancialDocumentImmutabilityException($"Party snapshots on issued invoice '{invoiceId}' are immutable.");
            }
        }

        private static void ValidateInvoice(EntityEntry<Invoice> entry, Invoice original)
        {
            var invoice = entry.Entity;
            var changed = entry.Properties
                .Where(property => property.IsModified && Differs(property.CurrentValue, PersistedValue(original, property)))
                .Select(property => property.Metadata.Name)
                .ToHashSet();

            var identity = changed.Where(IdentityProperties.Contains).ToArray();
            if (identity.Length > 0)
            {
                throw new FinancialDocumentImmutabilityException(
                    $"Invoice '{invoice.Id}' identity is immutable: {string.Join(", ", identity)}.");
            }

            if (entry.State == EntityState.Deleted || (invoice.IsDeleted && !original.IsDeleted))
            {
                if (original.Status != InvoiceStatus.Draft)
                {
                    throw new FinancialDocumentImmutabilityException($"Issued invoice '{invoice.Id}' cannot be deleted.");
                }

                return;
            }

            if (original.Status != InvoiceStatus.Draft)
            {
                var forbidden = changed
                    .Where(name => !TransitionProperties.Contains(name) && !TechnicalProperties.Contains(name))
                    .ToArray();
                if (forbidden.Length > 0)
                {
                    throw new FinancialDocumentImmutabilityException(
                        $"Issued invoice '{invoice.Id}' has immutable changes: {string.Join(", ", forbidden)}.");
                }
            }

            if (invoice.Status == original.Status)
            {
                var lifecycle = changed.Where(name => TransitionProperties.Contains(name) || IssuanceProperties.Contains(name)).ToArray();
                if (lifecycle.Length > 0)
                {
                    throw new FinancialDocumentImmutabilityException(
                        $"Invoice '{invoice.Id}' lifecycle metadata cannot change without a valid transition: {string.Join(", ", lifecycle)}.");
                }

                return;
            }

            ValidateTransition(invoice, original);
        }

        private static void ValidateTransition(Invoice invoice, Invoice original)
        {
            var notBeforePrevious = !original.LastStatusTransitionAtUtc.HasValue ||
                (invoice.LastStatusTransitionAtUtc.HasValue &&
                 invoice.LastStatusTransitionAtUtc.Value >= original.LastStatusTransitionAtUtc.Value);
            var valid = (original.Status, invoice.Status) switch
            {
                (InvoiceStatus.Draft, InvoiceStatus.Issued) =>
                    invoice.PublicNumber is not null &&
                    invoice.NumberSeries is not null &&
                    invoice.NumberSequence is > 0 &&
                    invoice.IssuedAtUtc.HasValue &&
                    invoice.LastStatusTransitionAtUtc == invoice.IssuedAtUtc &&
                    invoice.Issuer is not null &&
                    invoice.Recipient is not null &&
                    invoice.GrandTotal > 0,
                (InvoiceStatus.Issued or InvoiceStatus.Overdue, InvoiceStatus.Paid) =>
                    notBeforePrevious &&
                    (invoice.SourceType == FinancialDocumentSourceType.SubscriptionRenewal ||
                     (invoice.SourceType == FinancialDocumentSourceType.SubscriptionPurchase &&
                      invoice.SettlementPaymentTransactionId == invoice.SourcePaymentTransactionId)) &&
                    invoice.SettlementPaymentTransactionId.HasValue &&
                    invoice.PaidAtUtc.HasValue &&
                    invoice.PaidAtUtc <= invoice.LastStatusTransitionAtUtc,
                (InvoiceStatus.Issued, InvoiceStatus.Overdue) =>
                    notBeforePrevious &&
                    invoice.DueAtUtc.HasValue &&
                    invoice.LastStatusTransitionAtUtc > invoice.DueAtUtc,
                (InvoiceStatus.Draft or InvoiceStatus.Issued or InvoiceStatus.Overdue, InvoiceStatus.Void) =>
                    notBeforePrevious &&
                    invoice.VoidedAtUtc.HasValue &&
                    !string.IsNullOrWhiteSpace(invoice.VoidReason) &&
                    !string.IsNullOrWhiteSpace(invoice.VoidedBy) &&
                    invoice.LastStatusTransitionAtUtc == invoice.VoidedAtUtc,
                _ => false
            };
            if (!valid)
            {
                throw new FinancialDocumentImmutabilityException(
                    $"Invoice '{invoice.Id}' has an invalid lifecycle change from '{original.Status}' to '{invoice.Status}'.");
            }
        }
    }
}
