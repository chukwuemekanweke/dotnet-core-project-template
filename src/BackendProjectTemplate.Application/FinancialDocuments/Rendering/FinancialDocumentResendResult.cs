namespace BackendProjectTemplate.Application.FinancialDocuments.Rendering;

public enum FinancialDocumentResendResult
{
    Queued = 1,
    AlreadyQueued = 2,
    NotFound = 3,
    RecipientUnavailable = 4
}
