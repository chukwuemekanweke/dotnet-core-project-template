using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BackendProjectTemplate.Infrastructure.Persistence.Interceptors;

internal sealed class ExportConflictTranslationInterceptor : SaveChangesInterceptor
{
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        Translate(eventData.Exception);
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Translate(eventData.Exception);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private static void Translate(Exception exception)
    {
        if (exception is DbUpdateException
            {
                InnerException: PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: ExportPersistenceConstraints.RequesterIdempotencyUniqueIndexName
                }
            })
        {
            throw new ExportRequestOperationConflictException(
                "An export with the same requester idempotency key was committed concurrently.",
                exception);
        }
    }
}
