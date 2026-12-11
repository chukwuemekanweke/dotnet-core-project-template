namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

public sealed record ReceiptDetailReadModel(
    ReceiptListItemReadModel Summary,
    DocumentPartyReadModel Issuer,
    DocumentPartyReadModel Recipient,
    string BillingAccountDisplayName,
    InvoiceBreakdownReadModel? InvoiceBreakdown,
    int DocumentVersion);
