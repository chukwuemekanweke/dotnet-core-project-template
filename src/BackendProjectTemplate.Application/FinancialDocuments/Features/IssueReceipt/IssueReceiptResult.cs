namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;

public sealed record IssueReceiptResult(Guid ReceiptId, string PublicNumber, bool AlreadyExisted);
