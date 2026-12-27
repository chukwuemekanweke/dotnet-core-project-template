using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;

namespace BackendProjectTemplate.Application.FinancialDocuments;

/// <summary>
/// Re-reads a payment and everything it is attributed to from persisted records and turns it into
/// <see cref="VerifiedSettlementEvidence"/>. Shared by invoice issuance, invoice settlement and receipt issuance so all
/// three apply the same tenant, BillingAccount, source, currency, amount and wallet-credit checks. A rejection carries
/// the reason, so callers that require the evidence can fail with it instead of treating a null as success.
/// </summary>
public sealed class VerifiedSettlementEvidenceLoader(
    IRepository<BillingAccount> billingAccountRepository,
    IRepository<PaymentTransaction> paymentRepository,
    IRepository<WalletTransaction> walletTransactionRepository,
    IRepository<Wallet> walletRepository,
    IRepository<Currency> currencyRepository,
    IRepository<SubscriptionPurchase> subscriptionPurchaseRepository,
    IRepository<SubscriptionRenewal> subscriptionRenewalRepository)
{
    public async Task<VerifiedSettlementEvidenceResult> LoadAsync(
        Guid tenantId,
        Guid billingAccountId,
        Guid paymentTransactionId,
        CancellationToken cancellationToken)
    {
        var billingAccount = await billingAccountRepository.FirstOrDefaultAsync(
            new BillingAccountByTenantAndIdSpecification(tenantId, billingAccountId),
            cancellationToken);
        if (billingAccount is null)
        {
            return VerifiedSettlementEvidenceResult.Rejected(
                $"Billing account '{billingAccountId}' was not found for tenant '{tenantId}'.");
        }

        var payment = await paymentRepository.FirstOrDefaultAsync(
            new PaymentTransactionByTenantAndIdSpecification(tenantId, paymentTransactionId),
            cancellationToken);
        if (payment is null)
        {
            return VerifiedSettlementEvidenceResult.Rejected(
                $"Payment '{paymentTransactionId}' was not found for tenant '{tenantId}'.");
        }

        if (payment.PaymentIntent == PaymentIntent.WalletTopUp &&
            await DescribeWalletCreditProblemAsync(payment, cancellationToken) is { } walletProblem)
        {
            return VerifiedSettlementEvidenceResult.Rejected(walletProblem);
        }

        var purchase = payment.PaymentIntent == PaymentIntent.Subscription
            ? await subscriptionPurchaseRepository.FirstOrDefaultAsync(
                new SubscriptionPurchaseByTenantAndPaymentSpecification(tenantId, payment.Id),
                cancellationToken)
            : null;
        var renewal = payment.PaymentIntent == PaymentIntent.Subscription && purchase is null
            ? await subscriptionRenewalRepository.FirstOrDefaultAsync(
                new SubscriptionRenewalByPaymentTransactionSpecification(payment.Id),
                cancellationToken)
            : null;
        var currencyRecord = await currencyRepository.GetByIdAsync(payment.CurrencyId, cancellationToken)
            ?? throw new FinancialDocumentIssuanceException($"Currency '{payment.CurrencyId}' was not found.");

        try
        {
            return VerifiedSettlementEvidenceResult.Verified(VerifiedSettlementEvidence.FromSucceededPayment(
                payment,
                FinancialDocumentCurrency.FromReferenceData(currencyRecord),
                billingAccount,
                purchase,
                renewal));
        }
        catch (AggregateStateException exception)
        {
            // Only the evidence factory's own invariant rejections become a reason; anything else propagates.
            return VerifiedSettlementEvidenceResult.Rejected(
                $"Payment '{payment.Id}' for tenant '{tenantId}' and billing account '{billingAccount.Id}' is not verified settlement evidence: {exception.Message}");
        }
    }

    /// <summary>
    /// A wallet top-up is documented only after its credit commits: a WalletFunding credit for this payment, into a
    /// wallet owned by the paying stakeholder in the same tenant, for exactly the requested amount and currency.
    /// </summary>
    private async Task<string?> DescribeWalletCreditProblemAsync(PaymentTransaction payment, CancellationToken cancellationToken)
    {
        var credit = await walletTransactionRepository.FirstOrDefaultAsync(
            new WalletTransactionByPaymentTransactionSpecification(payment.Id),
            cancellationToken);
        if (credit is null)
        {
            return $"Wallet payment '{payment.Id}' for tenant '{payment.TenantId}' has no committed wallet credit.";
        }

        if (credit.TransactionType != WalletTransactionType.Credit ||
            credit.TransactionCategory != WalletTransactionCategory.WalletFunding ||
            credit.Amount != payment.Amount ||
            credit.CurrencyId != payment.CurrencyId)
        {
            return $"Wallet transaction '{credit.Id}' for payment '{payment.Id}' and tenant '{payment.TenantId}' is not an exact wallet-funding credit.";
        }

        var wallet = await walletRepository.GetByIdAsync(credit.WalletId, cancellationToken);
        return wallet is not null &&
            wallet.TenantId == payment.TenantId &&
            wallet.StakeholderId == payment.StakeholderId &&
            wallet.CurrencyId == payment.CurrencyId
            ? null
            : $"Wallet '{credit.WalletId}' credited by payment '{payment.Id}' does not belong to the paying stakeholder in tenant '{payment.TenantId}'.";
    }
}
