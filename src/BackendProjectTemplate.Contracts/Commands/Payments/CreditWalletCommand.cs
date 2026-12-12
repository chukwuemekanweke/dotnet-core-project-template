namespace BackendProjectTemplate.Contracts.Commands.Payments;

/// <summary>
/// Credits the payer's wallet for a verified wallet top-up. The message carries no amount: the consumer credits the
/// amount recorded on the persisted payment (the full amount when it succeeded, the collected amount when it was
/// underpaid). Messages published before amounts became actual currency values carried a minor-unit
/// <c>Amount</c> field; it is ignored, so a queued legacy message can never be credited at the wrong scale.
/// </summary>
public sealed record CreditWalletCommand(
    Guid PaymentTransactionId,
    string MerchantReference,
    Guid CurrencyId) : BaseCommand;
