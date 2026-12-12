namespace BackendProjectTemplate.Contracts.Commands.Payments;

/// <summary>
/// Fulfils a verified subscription payment. The message carries no amount: the consumer validates the purchase or
/// renewal against the persisted payment. Messages published before amounts became actual currency values carried a
/// minor-unit <c>Amount</c> field; it is ignored.
/// </summary>
public sealed record ActivateSubscriptionCommand(
    Guid PaymentTransactionId,
    string MerchantReference,
    Guid CurrencyId) : BaseCommand;
