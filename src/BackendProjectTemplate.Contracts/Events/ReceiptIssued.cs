namespace BackendProjectTemplate.Contracts.Events;

/// <summary>An original receipt was issued for a verified payment. Carries identifiers only.</summary>
public sealed record ReceiptIssued : BaseEvent
{
    public Guid ReceiptId { get; init; }
    public string PublicNumber { get; init; } = string.Empty;
    public Guid PaymentTransactionId { get; init; }
    public Guid BillingAccountId { get; init; }
    public Guid? RelatedInvoiceId { get; init; }
}
