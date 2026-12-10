using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BackendProjectTemplate.Infrastructure.Persistence.Interceptors;

internal sealed class FinancialDocumentConflictTranslationInterceptor : SaveChangesInterceptor
{
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        Translate(eventData.Exception);
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Translate(eventData.Exception);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    internal static void Translate(Exception exception)
    {
        if (exception is DbUpdateException
            {
                InnerException: PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: ReceiptConfiguration.SourcePurposeUniqueIndexName
                }
            })
        {
            throw new ReceiptAlreadyIssuedException(
                "A receipt for the same source and issuance purpose was committed concurrently.",
                exception);
        }
    }
}
