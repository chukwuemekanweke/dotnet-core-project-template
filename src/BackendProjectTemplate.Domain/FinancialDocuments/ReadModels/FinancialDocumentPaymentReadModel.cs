using BackendProjectTemplate.Contracts.Payments;

namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>The persisted payment behind a document. Provider payloads and instrument data are never read.</summary>
public sealed record FinancialDocumentPaymentReadModel(
    Guid PaymentTransactionId,
    string? ProviderName,
    PaymentMethodType MethodType,
    string MerchantReference,
    string? ProviderReference,
    DateTimeOffset? CompletedAtUtc);
