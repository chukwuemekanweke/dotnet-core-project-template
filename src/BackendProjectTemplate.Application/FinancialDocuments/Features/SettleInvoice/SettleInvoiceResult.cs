namespace BackendProjectTemplate.Application.FinancialDocuments.Features.SettleInvoice;

public sealed record SettleInvoiceResult(Guid InvoiceId, bool AlreadySettled);
