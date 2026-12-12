using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments;

/// <summary>
/// The verified commercial source of an invoice, built only from persisted records. Invoice creation and
/// issuance require it, so an invoice can never carry a source chain that was not proven against its tenant,
/// BillingAccount and currency.
/// </summary>
public sealed class InvoiceSourceAttribution
{
    public const int MaxExternalSourceIdLength = 100;

    private InvoiceSourceAttribution(
        BillingAccount billingAccount,
        FinancialDocumentSourceType sourceType,
        Guid? subscriptionPurchaseId,
        Guid? subscriptionRenewalId,
        Guid? sourcePaymentTransactionId,
        string? externalSourceId,
        Guid? requiredCurrencyId,
        decimal? agreedAmount)
    {
        TenantId = billingAccount.TenantId;
        BillingAccountId = billingAccount.Id;
        BillingAccountOwnerType = billingAccount.OwnerType;
        SourceType = sourceType;
        SubscriptionPurchaseId = subscriptionPurchaseId;
        SubscriptionRenewalId = subscriptionRenewalId;
        SourcePaymentTransactionId = sourcePaymentTransactionId;
        ExternalSourceId = externalSourceId;
        RequiredCurrencyId = requiredCurrencyId;
        AgreedAmount = agreedAmount;
    }

    public Guid TenantId { get; }
    public Guid BillingAccountId { get; }
    public BillingAccountOwnerType BillingAccountOwnerType { get; }
    public FinancialDocumentSourceType SourceType { get; }
    public Guid? SubscriptionPurchaseId { get; }
    public Guid? SubscriptionRenewalId { get; }
    public Guid? SourcePaymentTransactionId { get; }
    public string? ExternalSourceId { get; }

    /// <summary>The currency the source fixes, when it fixes one.</summary>
    public Guid? RequiredCurrencyId { get; }

    /// <summary>
    /// Source amount policy: a subscription-purchase invoice must total exactly the purchase's agreed price (tax
    /// inclusive), as an actual currency amount. External operations do not fix an amount in BE-DOC-01.
    /// </summary>
    public decimal? AgreedAmount { get; }

    /// <summary>
    /// A paid-plan initial purchase: the purchase, its source payment, the BillingAccount and the currency must form
    /// one consistent chain. Renewal charges are not purchases and are therefore not invoice sources in BE-DOC-01.
    /// </summary>
    public static InvoiceSourceAttribution ForSubscriptionPurchase(
        BillingAccount billingAccount,
        SubscriptionPurchase purchase,
        PaymentTransaction sourcePayment,
        FinancialDocumentCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(billingAccount);
        ArgumentNullException.ThrowIfNull(purchase);
        ArgumentNullException.ThrowIfNull(sourcePayment);
        ArgumentNullException.ThrowIfNull(currency);
        if (purchase.TenantId != billingAccount.TenantId || purchase.BillingAccountId != billingAccount.Id)
        {
            throw new AggregateStateException(
                $"Subscription purchase '{purchase.Id}' does not belong to billing account '{billingAccount.Id}'.");
        }

        if (purchase.ExpectedCurrencyId != currency.CurrencyId)
        {
            throw new AggregateStateException($"Subscription purchase '{purchase.Id}' currency does not match the invoice currency.");
        }

        if (sourcePayment.Id != purchase.PaymentTransactionId ||
            sourcePayment.TenantId != purchase.TenantId ||
            sourcePayment.PaymentIntent != PaymentIntent.Subscription ||
            sourcePayment.CurrencyId != purchase.ExpectedCurrencyId ||
            sourcePayment.Amount != purchase.ExpectedAmount ||
            sourcePayment.StakeholderId != purchase.InitiatedByStakeholderId)
        {
            throw new AggregateStateException(
                $"Source payment '{sourcePayment.Id}' is inconsistent with subscription purchase '{purchase.Id}'.");
        }

        decimal agreedAmount;
        try
        {
            agreedAmount = FinancialDocumentMoney.FromSourceAmount(purchase.ExpectedAmount, currency.DecimalPlaces, nameof(purchase));
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new AggregateStateException($"Subscription purchase '{purchase.Id}' does not have a valid agreed amount.");
        }

        return new InvoiceSourceAttribution(
            billingAccount,
            FinancialDocumentSourceType.SubscriptionPurchase,
            purchase.Id,
            null,
            sourcePayment.Id,
            null,
            currency.CurrencyId,
            agreedAmount);
    }

    public static InvoiceSourceAttribution ForSubscriptionRenewal(
        BillingAccount billingAccount,
        SubscriptionRenewal renewal,
        FinancialDocumentCurrency currency)
    {
        ArgumentNullException.ThrowIfNull(billingAccount);
        ArgumentNullException.ThrowIfNull(renewal);
        ArgumentNullException.ThrowIfNull(currency);
        if (renewal.TenantId != billingAccount.TenantId || renewal.BillingAccountId != billingAccount.Id)
        {
            throw new AggregateStateException(
                $"Subscription renewal '{renewal.Id}' does not belong to billing account '{billingAccount.Id}'.");
        }

        if (renewal.CurrencyId != currency.CurrencyId)
        {
            throw new AggregateStateException($"Subscription renewal '{renewal.Id}' currency does not match the invoice currency.");
        }

        decimal agreedAmount;
        try
        {
            agreedAmount = FinancialDocumentMoney.FromSourceAmount(renewal.ExpectedPrice, currency.DecimalPlaces, nameof(renewal));
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new AggregateStateException($"Subscription renewal '{renewal.Id}' does not have a valid agreed amount.");
        }

        return new InvoiceSourceAttribution(
            billingAccount,
            FinancialDocumentSourceType.SubscriptionRenewal,
            null,
            renewal.Id,
            null,
            null,
            currency.CurrencyId,
            agreedAmount);
    }

    /// <summary>
    /// An operation owned by another server-side Application slice. Only that slice may establish the reference,
    /// using its own persisted, server-generated operation id (never a client-supplied value). Such invoices
    /// cannot be settled in BE-DOC-01: a future settlement mechanism must bind a payment to the operation first.
    /// </summary>
    public static InvoiceSourceAttribution ForExternalBusinessOperation(BillingAccount billingAccount, string externalSourceId)
    {
        ArgumentNullException.ThrowIfNull(billingAccount);
        var normalized = externalSourceId?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > MaxExternalSourceIdLength)
        {
            throw new ArgumentException(
                $"External source id is required and must not exceed {MaxExternalSourceIdLength} characters.",
                nameof(externalSourceId));
        }

        return new InvoiceSourceAttribution(
            billingAccount,
            FinancialDocumentSourceType.ExternalBusinessOperation,
            null,
            null,
            null,
            normalized,
            null,
            null);
    }
}
