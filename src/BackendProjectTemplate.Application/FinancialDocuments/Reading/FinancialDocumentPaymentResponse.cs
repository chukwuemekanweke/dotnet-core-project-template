namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>
/// Customer-safe payment details: provider display name, payment method type and the merchant reference already exposed
/// by billing history. Provider references, payloads and instrument data are never included.
/// </summary>
public sealed record FinancialDocumentPaymentResponse(
    string? ProviderName,
    string? MethodType,
    string MerchantReference,
    DateTimeOffset? CompletedAtUtc);
