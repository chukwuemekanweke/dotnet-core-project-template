namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

public sealed record InvoiceDetailReadModel(
    InvoiceListItemReadModel Summary,
    DocumentPartyReadModel? Issuer,
    DocumentPartyReadModel? Recipient,
    IReadOnlyList<InvoiceLineReadModel> Lines,
    string BillingAccountDisplayName,
    Guid? SourcePaymentTransactionId,
    Guid? SettlementPaymentTransactionId,
    FinancialDocumentPaymentReadModel? Settlement,
    string? VoidReason,
    string? VoidedBy,
    DateTimeOffset? LastStatusTransitionAtUtc,
    DateTimeOffset CreatedAtUtc,
    int DocumentVersion);
