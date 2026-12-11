namespace BackendProjectTemplate.Contracts.Events;

/// <summary>
/// An invoice received its public number. Carries identifiers only; consumers reload the invoice snapshot.
/// <see cref="SettledByPaymentTransactionId"/> is set when an already-paid obligation was issued and settled atomically.
/// </summary>
public sealed record InvoiceIssued : BaseEvent
{
    public Guid InvoiceId { get; init; }
    public string PublicNumber { get; init; } = string.Empty;
    public int SourceType { get; init; }
    public Guid SourceId { get; init; }
    public Guid BillingAccountId { get; init; }
    public Guid? SettledByPaymentTransactionId { get; init; }
}
