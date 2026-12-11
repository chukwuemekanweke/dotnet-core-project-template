namespace BackendProjectTemplate.Application.Subscriptions.Features.GetBillingHistory;

/// <summary>
/// A subscription payment. <c>Amount</c> is in whole minor currency units. The invoice and receipt fields are null until
/// those documents have actually been issued (issuance is asynchronous after the payment is verified).
/// </summary>
public sealed record BillingHistoryItemResponse(
    Guid PaymentTransactionId,
    Guid SubscriptionId,
    string PlanCode,
    string PlanName,
    DateTimeOffset? BillingPeriodStartUtc,
    DateTimeOffset? BillingPeriodEndUtc,
    decimal Amount,
    string CurrencyCode,
    string PaymentStatus,
    string PaymentProviderName,
    DateTimeOffset? PaidAtUtc,
    string MerchantReference,
    DateTimeOffset CreatedAtUtc,
    Guid? InvoiceId = null,
    string? InvoiceNumber = null,
    Guid? ReceiptId = null,
    string? ReceiptNumber = null);
