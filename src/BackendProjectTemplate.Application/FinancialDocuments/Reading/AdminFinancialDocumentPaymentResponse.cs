namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>Administrative payment details; adds the payment id and provider reference. Raw provider payloads stay internal.</summary>
public sealed record AdminFinancialDocumentPaymentResponse(
    Guid PaymentTransactionId,
    string? ProviderName,
    string? MethodType,
    string MerchantReference,
    string? ProviderReference,
    DateTimeOffset? CompletedAtUtc);
