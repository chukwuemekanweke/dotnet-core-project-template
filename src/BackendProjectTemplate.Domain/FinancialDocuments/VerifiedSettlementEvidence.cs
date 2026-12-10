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
        decimal amount,
        DateTimeOffset verifiedAtUtc,
        string? providerReference)
    {
        TenantId = tenantId;
        PaymentTransactionId = paymentTransactionId;
        CurrencyId = currencyId;
        Amount = amount;
        VerifiedAtUtc = verifiedAtUtc;
        ProviderReference = providerReference;
    }

    public Guid TenantId { get; }
    public Guid PaymentTransactionId { get; }
    public Guid CurrencyId { get; }
    public decimal Amount { get; }
    public DateTimeOffset VerifiedAtUtc { get; }
    public string? ProviderReference { get; }

    public static VerifiedSettlementEvidence FromSucceededPayment(
        PaymentTransaction payment,
        byte currencyMinorUnitExponent)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (payment.PaymentStatus != PaymentStatus.Succeeded || !payment.CompletedAtUtc.HasValue)
        {
            throw new AggregateStateException($"Payment transaction '{payment.Id}' is not verified settlement evidence.");
        }

        decimal amount;
        try
        {
            amount = FinancialDocumentMoney.FromWholeMinorUnits(payment.Amount, currencyMinorUnitExponent);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new AggregateStateException(
                $"Payment transaction '{payment.Id}' does not contain a valid whole-minor-unit amount.");
        }

        return new VerifiedSettlementEvidence(
            payment.TenantId,
            payment.Id,
            payment.CurrencyId,
            amount,
            payment.CompletedAtUtc.Value,
            payment.ProviderReference);
    }
}
