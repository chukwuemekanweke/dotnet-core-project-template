using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Infrastructure.Persistence.Configurations;
using BackendProjectTemplate.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using System.Diagnostics;

namespace BackendProjectTemplate.Infrastructure.Persistence;

public sealed class FinancialDocumentNumberAllocator(AppDbContext dbContext) : IFinancialDocumentNumberAllocator
{
    internal const int MaximumAttempts = 10;

    public async Task<long> AllocateAsync(
        Guid tenantId,
        FinancialDocumentType documentType,
        string series,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant id is required.", nameof(tenantId));
        }

        var transaction = dbContext.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Document number allocation requires an active database transaction.");
        EnsureNoUnrelatedPendingChanges();
        var normalizedSeries = FinancialDocumentNumbers.NormalizeSeries(series);

        for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var savepoint = $"financial_document_number_{attempt}";
            await transaction.CreateSavepointAsync(savepoint, cancellationToken);

            var sequence = await dbContext.FinancialDocumentNumberSequences.SingleOrDefaultAsync(
                candidate => candidate.TenantId == tenantId &&
                    candidate.DocumentType == documentType &&
                    candidate.Series == normalizedSeries,
                cancellationToken);
            var allocatedValue = sequence is null
                ? AddNewSequence(tenantId, documentType, normalizedSeries)
                : sequence.Increment();

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.ReleaseSavepointAsync(savepoint, cancellationToken);
                DetachTrackedSequences();
                return allocatedValue;
            }
            catch (DbUpdateConcurrencyException exception)
            {
                await RecoverAttemptAsync(transaction, savepoint, cancellationToken);
                if (attempt == MaximumAttempts)
                {
                    throw new InvalidOperationException(
                        "Document number allocation retry limit was exhausted by concurrent updates.",
                        exception);
                }

                await DelayBeforeRetryAsync(attempt, cancellationToken);
            }
            catch (DbUpdateException exception) when (IsSequenceCreationConflict(exception))
            {
                await RecoverAttemptAsync(transaction, savepoint, cancellationToken);
                if (attempt == MaximumAttempts)
                {
                    throw new InvalidOperationException(
                        "Document number allocation retry limit was exhausted by concurrent sequence creation.",
                        exception);
                }

                await DelayBeforeRetryAsync(attempt, cancellationToken);
            }
        }

        throw new UnreachableException();
    }

    private long AddNewSequence(Guid tenantId, FinancialDocumentType documentType, string series)
    {
        var sequence = FinancialDocumentNumberSequence.Create(tenantId, documentType, series);
        dbContext.FinancialDocumentNumberSequences.Add(sequence);
        return sequence.LastAllocatedValue;
    }

    private async Task RecoverAttemptAsync(
        IDbContextTransaction transaction,
        string savepoint,
        CancellationToken cancellationToken)
    {
        await transaction.RollbackToSavepointAsync(savepoint, cancellationToken);
        await transaction.ReleaseSavepointAsync(savepoint, cancellationToken);
        DetachTrackedSequences();
    }

    private void EnsureNoUnrelatedPendingChanges()
    {
        var unrelated = dbContext.ChangeTracker.Entries()
            .Any(entry =>
                entry.Entity is not FinancialDocumentNumberSequence &&
                entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
        if (unrelated)
        {
            throw new InvalidOperationException(
                "Document numbers must be allocated before staging other persistence changes in the transaction.");
        }
    }

    private void DetachTrackedSequences()
    {
        foreach (var entry in dbContext.ChangeTracker.Entries<FinancialDocumentNumberSequence>())
        {
            entry.State = EntityState.Detached;
        }
    }

    private static Task DelayBeforeRetryAsync(int attempt, CancellationToken cancellationToken) =>
        Task.Delay(
            TimeSpan.FromMilliseconds((attempt * attempt * 5) + Random.Shared.Next(0, 10)),
            cancellationToken);

    private static bool IsSequenceCreationConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: FinancialDocumentNumberSequenceConfiguration.PrimaryKeyName
        };
}
