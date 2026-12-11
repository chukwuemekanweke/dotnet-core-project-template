namespace BackendProjectTemplate.Application.Subscriptions.Features.GetSubscriptionPurchaseStatus;

/// <summary>
/// Purchase status. The invoice and receipt fields are null until those documents have actually been issued; a
/// succeeded payment with null document references is a valid temporary state while issuance completes.
/// </summary>
public sealed record GetSubscriptionPurchaseStatusResponse(
    Guid PurchaseId,
    Guid SubscriptionId,
    string MerchantReference,
    string Status,
    string PaymentStatus,
    string SubscriptionStatus,
    string FulfillmentStatus,
    bool IsTerminal,
    bool ShouldContinuePolling,
    decimal Amount,
    string CurrencyCode,
    string PaymentProviderName,
    string PaymentMethodType,
    DateTimeOffset? PaymentExpiresAtUtc,
    DateTimeOffset? PaymentCompletedAtUtc,
    DateTimeOffset? FulfilledAtUtc,
    DateTimeOffset? FulfillmentBlockedAtUtc,
    string? FulfillmentBlockedReason,
    DateTimeOffset? CurrentPeriodEndUtc,
    Guid? InvoiceId = null,
    string? InvoiceNumber = null,
    Guid? ReceiptId = null,
    string? ReceiptNumber = null);
