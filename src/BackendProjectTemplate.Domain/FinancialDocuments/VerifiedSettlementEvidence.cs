using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// The only bridge from persisted payment truth into financial documents. It represents a verified external
/// collection (a <see cref="PaymentStatus.Succeeded"/> payment with a completion instant), attributed to one
/// BillingAccount from persisted ownership records, never from caller-supplied attribution. It does not claim
/// that a wallet was credited or that a subscription was fulfilled.
/// </summary>
public sealed class VerifiedSettlementEvidence
{
    private VerifiedSettlementEvidence(
        PaymentTransaction payment,
        BillingAccount billingAccount,
        Guid? subscriptionPurchaseId,
        Guid? subscriptionRenewalId,
        FinancialDocumentCurrency currency,
        decimal amount)
    {
        TenantId = payment.TenantId;
        BillingAccountId = billingAccount.Id;
        BillingAccountOwnerType = billingAccount.OwnerType;
        PaymentTransactionId = payment.Id;
        PaymentIntent = payment.PaymentIntent;
        SubscriptionPurchaseId = subscriptionPurchaseId;
        SubscriptionRenewalId = subscriptionRenewalId;
        Currency = currency;
        Amount = amount;
        VerifiedAtUtc = payment.CompletedAtUtc!.Value;
        ProviderReference = payment.ProviderReference;
    }

    public Guid TenantId { get; }
    public Guid BillingAccountId { get; }
    public BillingAccountOwnerType BillingAccountOwnerType { get; }
    public Guid PaymentTransactionId { get; }
    public PaymentIntent PaymentIntent { get; }
    public Guid? SubscriptionPurchaseId { get; }
    public Guid? SubscriptionRenewalId { get; }
    public FinancialDocumentCurrency Currency { get; }
    public Guid CurrencyId => Currency.CurrencyId;

    /// <summary>The payment's actual currency amount, unchanged.</summary>
    public decimal Amount { get; }

    /// <summary>The financial event instant: when the payment was verified as collected.</summary>
    public DateTimeOffset VerifiedAtUtc { get; }

    public string? ProviderReference { get; }

    /// <summary>
    /// Proves a succeeded payment belongs to <paramref name="billingAccount"/>. Wallet top-ups require the payer to
    /// own a stakeholder BillingAccount. Subscription payments require the persisted initial
    /// <see cref="SubscriptionPurchase"/> that correlates the payment; renewal charges have no purchase and are
    /// unsupported in BE-DOC-01 rather than attributed to a fabricated purchase.
    /// </summary>
    public static VerifiedSettlementEvidence FromSucceededPayment(
        PaymentTransaction payment,
        FinancialDocumentCurrency currency,
        BillingAccount billingAccount,
        SubscriptionPurchase? subscriptionPurchase,
        SubscriptionRenewal? subscriptionRenewal = null)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(billingAccount);
        if (payment.PaymentStatus != PaymentStatus.Succeeded || !payment.CompletedAtUtc.HasValue)
        {
            throw new AggregateStateException($"Payment transaction '{payment.Id}' is not verified settlement evidence.");
        }

        if (payment.CurrencyId != currency.CurrencyId)
        {
            throw new AggregateStateException($"Payment transaction '{payment.Id}' currency does not match its reference data.");
        }

        if (billingAccount.TenantId != payment.TenantId)
        {
            throw new AggregateStateException($"Payment transaction '{payment.Id}' belongs to another tenant.");
        }

        switch (payment.PaymentIntent)
        {
            case PaymentIntent.WalletTopUp:
                if (subscriptionPurchase is not null || subscriptionRenewal is not null ||
                    billingAccount.OwnerType != BillingAccountOwnerType.Stakeholder ||
                    billingAccount.StakeholderId != payment.StakeholderId)
                {
                    throw new AggregateStateException(
                        $"Wallet top-up '{payment.Id}' is not attributable to billing account '{billingAccount.Id}'.");
                }

                break;
            case PaymentIntent.Subscription:
                if ((subscriptionPurchase is null) == (subscriptionRenewal is null))
                {
                    throw new AggregateStateException(
                        $"Subscription payment '{payment.Id}' must match exactly one purchase or renewal.");
                }

                if (subscriptionPurchase is not null &&
                    (subscriptionPurchase.PaymentTransactionId != payment.Id ||
                     subscriptionPurchase.TenantId != payment.TenantId ||
                     subscriptionPurchase.BillingAccountId != billingAccount.Id ||
                     subscriptionPurchase.ExpectedCurrencyId != payment.CurrencyId ||
                     subscriptionPurchase.ExpectedAmount != payment.Amount ||
                     subscriptionPurchase.InitiatedByStakeholderId != payment.StakeholderId))
                {
                    throw new AggregateStateException(
                        $"Subscription payment '{payment.Id}' does not match purchase '{subscriptionPurchase.Id}' and billing account '{billingAccount.Id}'.");
                }

                if (subscriptionRenewal is not null &&
                    (subscriptionRenewal.TenantId != payment.TenantId ||
                     subscriptionRenewal.BillingAccountId != billingAccount.Id ||
                     subscriptionRenewal.PayerStakeholderId != payment.StakeholderId ||
                     subscriptionRenewal.CurrencyId != payment.CurrencyId ||
                     subscriptionRenewal.ExpectedPrice != payment.Amount ||
                     !subscriptionRenewal.Attempts.Any(attempt => attempt.PaymentTransactionId == payment.Id)))
                {
                    throw new AggregateStateException(
                        $"Subscription payment '{payment.Id}' does not match renewal '{subscriptionRenewal.Id}' and billing account '{billingAccount.Id}'.");
                }

                break;
            default:
                throw new AggregateStateException($"Payment intent '{payment.PaymentIntent}' is not supported for financial documents.");
        }

        decimal amount;
        try
        {
            amount = FinancialDocumentMoney.FromSourceAmount(payment.Amount, currency.DecimalPlaces, nameof(payment));
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new AggregateStateException(
                $"Payment transaction '{payment.Id}' does not contain a valid amount for its currency.");
        }

        return new VerifiedSettlementEvidence(
            payment,
            billingAccount,
            subscriptionPurchase?.Id,
            subscriptionRenewal?.Id,
            currency,
            amount);
    }
}
