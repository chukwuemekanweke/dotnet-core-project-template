namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>
/// Serialized form of a document list cursor: the sort it belongs to, the last document's sort key in invariant text
/// (null when that document's key is null) and its id.
/// </summary>
public sealed record FinancialDocumentCursorPayload(string Sort, string Direction, string? Key, Guid Id);
