namespace BackendProjectTemplate.WebAPI.Features.Payments;

/// <summary>Published <c>code</c> values for payment, payment provider and wallet errors. Never rename or reuse a value.</summary>
public static class PaymentErrorCodes
{
    public const string PaymentNotFound = "payment_not_found";
    public const string PaymentProviderNotFound = "payment_provider_not_found";
    public const string WalletTransactionNotFound = "wallet_transaction_not_found";
}
