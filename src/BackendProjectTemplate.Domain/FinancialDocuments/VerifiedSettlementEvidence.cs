using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments;

public sealed class VerifiedSettlementEvidence
{
    private VerifiedSettlementEvidence(
        Guid tenantId,
        Guid paymentTransactionId,
        Guid currencyId,
        long amountMinorUnits,
        DateTimeOffset verifiedAtUtc,
        string? providerReference)
    {
        TenantId = tenantId;
        PaymentTransactionId = paymentTransactionId;
        CurrencyId = currencyId;
        AmountMinorUnits = amountMinorUnits;
        VerifiedAtUtc = verifiedAtUtc;
        ProviderReference = providerReference;
    }

    public Guid TenantId { get; }
    public Guid PaymentTransactionId { get; }
    public Guid CurrencyId { get; }
    public long AmountMinorUnits { get; }
    public DateTimeOffset VerifiedAtUtc { get; }
    public string? ProviderReference { get; }

    public static VerifiedSettlementEvidence FromSucceededPayment(PaymentTransaction payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (payment.PaymentStatus != PaymentStatus.Succeeded || !payment.CompletedAtUtc.HasValue)
        {
            throw new AggregateStateException($"Payment transaction '{payment.Id}' is not verified settlement evidence.");
        }

        if (payment.Amount <= 0 || payment.Amount != decimal.Truncate(payment.Amount) || payment.Amount > long.MaxValue)
        {
            throw new AggregateStateException($"Payment transaction '{payment.Id}' does not contain a valid whole-minor-unit amount.");
        }

        return new VerifiedSettlementEvidence(
            payment.TenantId,
            payment.Id,
            payment.CurrencyId,
            checked((long)payment.Amount),
            payment.CompletedAtUtc.Value,
            payment.ProviderReference);
    }
}
