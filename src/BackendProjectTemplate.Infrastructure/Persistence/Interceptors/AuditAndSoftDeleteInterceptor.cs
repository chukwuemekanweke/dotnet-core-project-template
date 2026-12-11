using BackendProjectTemplate.Domain.Common.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BackendProjectTemplate.Infrastructure.Persistence.Interceptors;

internal sealed class AuditAndSoftDeleteInterceptor(
    ICurrentActor currentActor,
    TimeProvider timeProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        ApplyRules(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ApplyRules(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void ApplyRules(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var actorId = currentActor.ActorId;

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            if (entry.Entity is IAuditableEntity auditable)
            {
                if (entry.State == EntityState.Added)
                {
                    auditable.SetCreatedAudit(now, actorId);
                }

                if (entry.State is EntityState.Added or EntityState.Modified)
                {
                    auditable.SetUpdatedAudit(now, actorId);
                }
            }

            if (entry.Entity is ISoftDelete softDelete && entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                softDelete.SetDeletedAudit(now, actorId);

                // Owned values share the owner's row: left Deleted, EF would null their columns in the soft-delete UPDATE.
                foreach (var owned in entry.References)
                {
                    if (owned.Metadata.TargetEntityType.IsOwned() && owned.TargetEntry is { State: EntityState.Deleted } ownedEntry)
                    {
                        ownedEntry.State = EntityState.Unchanged;
                    }
                }

                if (entry.Entity is IAuditableEntity deletedAuditable)
                {
                    deletedAuditable.SetUpdatedAudit(now, actorId);
                }
            }
        }
    }
}
