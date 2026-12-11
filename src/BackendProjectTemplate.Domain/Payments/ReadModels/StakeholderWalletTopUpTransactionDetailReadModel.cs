using BackendProjectTemplate.Contracts.Payments;

namespace BackendProjectTemplate.Domain.Payments.ReadModels;

public sealed record StakeholderWalletTopUpTransactionDetailReadModel(
    Guid WalletTransactionId,
    string TransactionTitle,
    string? Description,
    string MerchantReference,
    decimal Amount,
    string CurrencyCode,
    PaymentMethodType PaymentMethodType,
    string PaymentProviderName,
    DateTimeOffset Timestamp,
    Guid? ReceiptId = null,
    string? ReceiptNumber = null);
