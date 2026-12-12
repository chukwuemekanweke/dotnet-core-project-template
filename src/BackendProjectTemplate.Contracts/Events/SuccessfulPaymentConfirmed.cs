using BackendProjectTemplate.Contracts.Payments;

namespace BackendProjectTemplate.Contracts.Events;

/// <summary>
/// A payment was verified as collected. It deliberately carries no amount: every consumer reads the authoritative
/// amount from the persisted payment. Events published before amounts became actual currency values carried a
/// minor-unit <c>Amount</c> field; it is ignored.
/// </summary>
public sealed record SuccessfulPaymentConfirmed : BaseEvent
{
    public Guid PaymentTransactionId { get; init; }
    public string MerchantReference { get; init; } = string.Empty;
    public PaymentIntent PaymentIntent { get; init; }
    public Guid PaymentProviderId { get; init; }
    public Guid CurrencyId { get; init; }
}
