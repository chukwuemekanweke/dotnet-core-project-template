using BackendProjectTemplate.Domain.Common.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Entities;

/// <summary>
/// Records how often reconciliation has re-requested document work for one operation, so a request that is still in
/// flight is not duplicated and an operation that keeps failing stops generating commands once its request budget is
/// spent. Deleting the row (or resetting <see cref="RequestCount"/>) makes the operation eligible again.
/// </summary>
public sealed class FinancialDocumentReconciliationRequest : Entity, IAggregateRoot
{
    private FinancialDocumentReconciliationRequest()
    {
    }

    private FinancialDocumentReconciliationRequest(
        Guid tenantId,
        FinancialDocumentReconciliationOperation operation,
        Guid sourceId,
        Guid commandMessageId,
        DateTimeOffset requestedAtUtc)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant id is required.", nameof(tenantId));
        }

        if (sourceId == Guid.Empty)
        {
            throw new ArgumentException("Source id is required.", nameof(sourceId));
        }

        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unsupported reconciliation operation.");
        }

        TenantId = tenantId;
        Operation = operation;
        SourceId = sourceId;
        LastCommandMessageId = commandMessageId != Guid.Empty
            ? commandMessageId
            : throw new ArgumentException("Command message id is required.", nameof(commandMessageId));
        RequestCount = 1;
        LastRequestedAtUtc = requestedAtUtc;
    }

    public Guid TenantId { get; private set; }
    public FinancialDocumentReconciliationOperation Operation { get; private set; }

    /// <summary>The payment (for <see cref="FinancialDocumentReconciliationOperation.PaymentDocuments"/>) or renewal.</summary>
    public Guid SourceId { get; private set; }

    public int RequestCount { get; private set; }
    public DateTimeOffset LastRequestedAtUtc { get; private set; }
    /// <summary>
    /// Identifies the most recently enqueued outbox command. Reconciliation must not enqueue an equivalent command
    /// while this one remains undispatched, regardless of the normal recheck delay.
    /// </summary>
    public Guid? LastCommandMessageId { get; private set; }

    public static FinancialDocumentReconciliationRequest Create(
        Guid tenantId,
        FinancialDocumentReconciliationOperation operation,
        Guid sourceId,
        Guid commandMessageId,
        DateTimeOffset requestedAtUtc) =>
        new(tenantId, operation, sourceId, commandMessageId, requestedAtUtc);

    public void RecordRequest(Guid commandMessageId, DateTimeOffset requestedAtUtc)
    {
        if (commandMessageId == Guid.Empty)
        {
            throw new ArgumentException("Command message id is required.", nameof(commandMessageId));
        }

        RequestCount++;
        LastCommandMessageId = commandMessageId;
        LastRequestedAtUtc = requestedAtUtc;
    }
}
