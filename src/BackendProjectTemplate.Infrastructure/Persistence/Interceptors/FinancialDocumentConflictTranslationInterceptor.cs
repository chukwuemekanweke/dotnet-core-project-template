using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using System.Runtime.ExceptionServices;

namespace BackendProjectTemplate.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Translates only the explicitly recognized PostgreSQL failures that protect financial documents into domain
/// exceptions: the original-receipt and settlement-payment unique indexes, the live-invoice-per-purchase index,
/// invoice row-version conflicts, and the integrity triggers. Every other database failure propagates unchanged.
/// </summary>
internal sealed class FinancialDocumentConflictTranslationInterceptor : SaveChangesInterceptor
{
    public const string TriggerConstraintPrefix = "TR_FinancialDocuments_";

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

    // EF reports row-version conflicts through this hook rather than SaveChangesFailed, and wraps anything thrown
    // here in a DbUpdateException; Translate unwraps it again when SaveChangesFailed sees that wrapper.
    public override InterceptionResult ThrowingConcurrencyException(
        ConcurrencyExceptionEventData eventData,
        InterceptionResult result)
    {
        Translate(eventData.Exception);
        return base.ThrowingConcurrencyException(eventData, result);
    }

    public override ValueTask<InterceptionResult> ThrowingConcurrencyExceptionAsync(
        ConcurrencyExceptionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        Translate(eventData.Exception);
        return base.ThrowingConcurrencyExceptionAsync(eventData, result, cancellationToken);
    }

    internal static void Translate(Exception exception)
    {
        if (exception is DbUpdateException { InnerException: FinancialDocumentConcurrencyException translated })
        {
            ExceptionDispatchInfo.Capture(translated).Throw();
        }

        if (exception is DbUpdateConcurrencyException concurrencyException &&
            concurrencyException.Entries.Any(entry =>
                entry.Entity is Invoice or InvoiceLine or Receipt or DocumentPartySnapshot or TaxSnapshot))
        {
            throw new FinancialDocumentConcurrencyException(
                "The financial document was changed by another operation. Reload it and retry.",
                exception);
        }

        if (exception is not DbUpdateException { InnerException: PostgresException postgresException })
        {
            return;
        }

        switch (postgresException)
        {
            case { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: ReceiptConfiguration.OriginalPaymentUniqueIndexName }:
                throw new ReceiptAlreadyIssuedException(
                    "An original receipt for the same verified payment was committed concurrently.",
                    exception);
            case { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: InvoiceConfiguration.SettlementPaymentUniqueIndexName }:
                throw new InvoiceSettlementConflictException(
                    "The verified payment has already settled another invoice.",
                    exception);
            case { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: InvoiceConfiguration.SubscriptionPurchaseUniqueIndexName }:
                throw new InvoiceSourceConflictException(
                    "A live invoice already documents the subscription purchase.",
                    exception);
            case { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: InvoiceConfiguration.SubscriptionRenewalUniqueIndexName }:
                throw new InvoiceSourceConflictException(
                    "An invoice already documents the subscription renewal.",
                    exception);
            case { SqlState: PostgresErrorCodes.IntegrityConstraintViolation } when
                postgresException.ConstraintName?.StartsWith(TriggerConstraintPrefix, StringComparison.Ordinal) == true:
                throw new FinancialDocumentImmutabilityException(postgresException.MessageText, exception);
        }
    }
}
