using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;

namespace BackendProjectTemplate.Application.FinancialDocuments.Sources;

/// <summary>
/// Re-proves an invoice's complete source chain from persisted records: tenant-scoped BillingAccount, currency
/// reference data (id, code and ISO 4217 exponent) and, for subscription purchases, the purchase and its source
/// payment. Invoice creation and issuance use it before any document number is allocated.
/// </summary>
public sealed class InvoiceSourceVerifier(
    IRepository<BillingAccount> billingAccountRepository,
    IRepository<Currency> currencyRepository,
    IRepository<SubscriptionPurchase> subscriptionPurchaseRepository,
    IRepository<PaymentTransaction> paymentRepository)
{
    public async Task<InvoiceSourceVerification> VerifyAsync(InvoiceSourceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var billingAccount = await billingAccountRepository.FirstOrDefaultAsync(
            new BillingAccountByTenantAndIdSpecification(request.TenantId, request.BillingAccountId),
            cancellationToken);
        if (billingAccount is null)
        {
            return InvoiceSourceVerification.Rejected(InvoiceSourceVerificationFailure.BillingAccountNotFound);
        }

        var currencyRecord = await currencyRepository.GetByIdAsync(request.CurrencyId, cancellationToken);
        if (currencyRecord is null)
        {
            return InvoiceSourceVerification.Rejected(InvoiceSourceVerificationFailure.CurrencyNotFound);
        }

        FinancialDocumentCurrency currency;
        try
        {
            currency = FinancialDocumentCurrency.FromReferenceData(currencyRecord);
        }
        catch (AggregateStateException exception)
        {
            return InvoiceSourceVerification.Rejected(InvoiceSourceVerificationFailure.CurrencyUnsupported, exception.Message);
        }

        return request.SourceType switch
        {
            FinancialDocumentSourceType.SubscriptionPurchase =>
                await VerifySubscriptionPurchaseAsync(request, billingAccount, currency, cancellationToken),
            FinancialDocumentSourceType.ExternalBusinessOperation => VerifyExternalOperation(request, billingAccount, currency),
            _ => InvoiceSourceVerification.Rejected(InvoiceSourceVerificationFailure.SourceTypeUnsupported)
        };
    }

    private async Task<InvoiceSourceVerification> VerifySubscriptionPurchaseAsync(
        InvoiceSourceRequest request,
        BillingAccount billingAccount,
        FinancialDocumentCurrency currency,
        CancellationToken cancellationToken)
    {
        if (!request.SubscriptionPurchaseId.HasValue || !string.IsNullOrWhiteSpace(request.ExternalSourceId))
        {
            return InvoiceSourceVerification.Rejected(InvoiceSourceVerificationFailure.SourceMismatch, "Exactly a purchase reference is required.");
        }

        var purchase = await subscriptionPurchaseRepository.FirstOrDefaultAsync(
            new SubscriptionPurchaseByTenantAndIdSpecification(request.TenantId, request.SubscriptionPurchaseId.Value),
            cancellationToken);
        if (purchase is null)
        {
            return InvoiceSourceVerification.Rejected(InvoiceSourceVerificationFailure.SubscriptionPurchaseNotFound);
        }

        var sourcePayment = await paymentRepository.FirstOrDefaultAsync(
            new PaymentTransactionByTenantAndIdSpecification(request.TenantId, purchase.PaymentTransactionId),
            cancellationToken);
        if (sourcePayment is null)
        {
            return InvoiceSourceVerification.Rejected(InvoiceSourceVerificationFailure.SourcePaymentNotFound);
        }

        try
        {
            return InvoiceSourceVerification.Success(
                InvoiceSourceAttribution.ForSubscriptionPurchase(billingAccount, purchase, sourcePayment, currency),
                currency);
        }
        catch (AggregateStateException exception)
        {
            return InvoiceSourceVerification.Rejected(InvoiceSourceVerificationFailure.SourceMismatch, exception.Message);
        }
    }

    private static InvoiceSourceVerification VerifyExternalOperation(
        InvoiceSourceRequest request,
        BillingAccount billingAccount,
        FinancialDocumentCurrency currency)
    {
        if (request.SubscriptionPurchaseId.HasValue)
        {
            return InvoiceSourceVerification.Rejected(InvoiceSourceVerificationFailure.SourceMismatch, "External operations carry no purchase.");
        }

        try
        {
            return InvoiceSourceVerification.Success(
                InvoiceSourceAttribution.ForExternalBusinessOperation(billingAccount, request.ExternalSourceId!),
                currency);
        }
        catch (ArgumentException exception)
        {
            return InvoiceSourceVerification.Rejected(InvoiceSourceVerificationFailure.SourceMismatch, exception.Message);
        }
    }
}
