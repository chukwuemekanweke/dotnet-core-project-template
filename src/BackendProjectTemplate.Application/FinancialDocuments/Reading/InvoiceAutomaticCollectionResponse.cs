namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>Automatic collection state of a renewal invoice's obligation, using the renewal's own status names.</summary>
public sealed record InvoiceAutomaticCollectionResponse(
    string RenewalStatus,
    DateTimeOffset? NextAttemptAtUtc,
    DateTimeOffset? CollectionDeadlineUtc);
