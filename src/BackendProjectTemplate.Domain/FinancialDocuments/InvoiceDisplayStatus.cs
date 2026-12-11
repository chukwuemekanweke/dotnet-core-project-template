namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// Read-side presentation of an invoice's lifecycle. The persisted <see cref="InvoiceStatus"/> stays authoritative;
/// <see cref="Overdue"/> is derived at read time from an issued invoice's due date because no background process
/// transitions invoices when they fall due. Display status is not payment eligibility.
/// </summary>
public enum InvoiceDisplayStatus
{
    Draft = 1,
    Issued = 2,
    Overdue = 3,
    Paid = 4,
    Void = 5
}
