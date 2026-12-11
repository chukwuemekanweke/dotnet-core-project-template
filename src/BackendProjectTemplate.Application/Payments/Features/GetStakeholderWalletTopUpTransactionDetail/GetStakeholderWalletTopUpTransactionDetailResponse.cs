namespace BackendProjectTemplate.Application.Payments.Features.GetStakeholderWalletTopUpTransactionDetail;

/// <summary>
/// A wallet top-up. Wallet funding produces a receipt but never an invoice; the receipt fields are null until the
/// receipt has actually been issued.
/// </summary>
public sealed record GetStakeholderWalletTopUpTransactionDetailResponse(
    Guid WalletTransactionId,
    string TransactionTitle,
    string? Description,
    string MerchantReference,
    decimal Amount,
    string CurrencyCode,
    string PaymentMethodType,
    string PaymentProviderName,
    DateTimeOffset Timestamp,
    Guid? ReceiptId = null,
    string? ReceiptNumber = null);