namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// The single definition of an invoice's display status. An invoice is overdue only while it is still awaiting payment
/// (<see cref="InvoiceStatus.Issued"/> or an explicitly recorded <see cref="InvoiceStatus.Overdue"/>) and the evaluation
/// instant is strictly after its due date, matching <c>Invoice.MarkOverdue</c>. Paid, void and draft invoices are never
/// overdue. Read-model queries that filter by display status must mirror these rules.
/// </summary>
public static class InvoiceDisplayStatusRules
{
    public static InvoiceDisplayStatus Resolve(InvoiceStatus status, DateTimeOffset? dueAtUtc, DateTimeOffset nowUtc) =>
        status switch
        {
            InvoiceStatus.Draft => InvoiceDisplayStatus.Draft,
            InvoiceStatus.Paid => InvoiceDisplayStatus.Paid,
            InvoiceStatus.Void => InvoiceDisplayStatus.Void,
            InvoiceStatus.Overdue => InvoiceDisplayStatus.Overdue,
            InvoiceStatus.Issued when dueAtUtc.HasValue && dueAtUtc.Value < nowUtc => InvoiceDisplayStatus.Overdue,
            InvoiceStatus.Issued => InvoiceDisplayStatus.Issued,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown invoice status.")
        };
}
