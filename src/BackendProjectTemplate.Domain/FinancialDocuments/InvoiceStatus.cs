namespace BackendProjectTemplate.Domain.FinancialDocuments;

public enum InvoiceStatus
{
    Draft = 1,
    Issued = 2,
    Paid = 3,
    Overdue = 4,
    Void = 5
}
