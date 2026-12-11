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
        RequestCount = 1;
        LastRequestedAtUtc = requestedAtUtc;
    }

    public Guid TenantId { get; private set; }
    public FinancialDocumentReconciliationOperation Operation { get; private set; }

    /// <summary>The payment (for <see cref="FinancialDocumentReconciliationOperation.PaymentDocuments"/>) or renewal.</summary>
    public Guid SourceId { get; private set; }

    public int RequestCount { get; private set; }
    public DateTimeOffset LastRequestedAtUtc { get; private set; }

    public static FinancialDocumentReconciliationRequest Create(
        Guid tenantId,
        FinancialDocumentReconciliationOperation operation,
        Guid sourceId,
        DateTimeOffset requestedAtUtc) =>
        new(tenantId, operation, sourceId, requestedAtUtc);

    public void RecordRequest(DateTimeOffset requestedAtUtc)
    {
        RequestCount++;
        LastRequestedAtUtc = requestedAtUtc;
    }
}
