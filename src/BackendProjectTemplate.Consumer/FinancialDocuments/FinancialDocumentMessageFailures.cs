using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.FinancialDocuments;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;

namespace BackendProjectTemplate.Consumer.FinancialDocuments;

/// <summary>
/// Translates application and domain failures that retrying cannot fix into
/// <see cref="CannotProcessMessageNonTransientException"/>, so the message is dead-lettered at once (and kept for replay
/// after remediation) instead of spending its retry budget. Every other exception propagates unchanged and is
/// requeued by the broker up to the delivery limit; cancellation is never translated.
/// </summary>
public static class FinancialDocumentMessageFailures
{
    public static async Task TranslateAsync(Func<Task> process)
    {
        try
        {
            await process();
        }
        catch (Exception exception) when (exception is
            FinancialDocumentIssuanceException or
            InvoiceSettlementConflictException or
            FinancialDocumentImmutabilityException or
            AggregateStateException)
        {
            throw new CannotProcessMessageNonTransientException(exception.Message, exception);
        }
    }

    public static CannotProcessMessageNonTransientException NonTransient(string message) => new(message);
}
