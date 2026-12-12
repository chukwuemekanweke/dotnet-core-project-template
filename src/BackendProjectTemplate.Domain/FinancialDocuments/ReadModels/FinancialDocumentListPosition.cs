namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// Keyset position of a document within a sorted list: the value of the active sort key and the document id that breaks
/// ties. Only the field matching the sort key's kind is set (<see cref="Timestamp"/> for date sorts, <see cref="Amount"/>
/// for total/amount, <see cref="Number"/> for number); all three are null when that document's key is null.
/// </summary>
public sealed record FinancialDocumentListPosition(DateTimeOffset? Timestamp, decimal? Amount, string? Number, Guid Id);
