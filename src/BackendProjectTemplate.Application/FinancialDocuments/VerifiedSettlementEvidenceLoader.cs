using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Specifications;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Microsoft.Extensions.Logging;

namespace BackendProjectTemplate.Application.FinancialDocuments;

/// <summary>
/// Re-reads a payment and everything it is attributed to from persisted records and turns it into
/// <see cref="VerifiedSettlementEvidence"/>. Shared by invoice issuance, invoice settlement and receipt issuance so all
/// three apply the same tenant, BillingAccount, source, currency, amount and wallet-credit checks.
/// </summary>
public sealed class VerifiedSettlementEvidenceLoader(
    IRepository<BillingAccount> billingAccountRepository,
    IRepository<PaymentTransaction> paymentRepository,
    IRepository<WalletTransaction> walletTransactionRepository,
    IRepository<Wallet> walletRepository,
    IRepository<Currency> currencyRepository,
    IRepository<SubscriptionPurchase> subscriptionPurchaseRepository,
    IRepository<SubscriptionRenewal> subscriptionRenewalRepository,
    ILogger<VerifiedSettlementEvidenceLoader> logger)
{
    public async Task<VerifiedSettlementEvidence?> LoadAsync(
        Guid tenantId,
        Guid billingAccountId,
        Guid paymentTransactionId,
        CancellationToken cancellationToken)
    {
        var billingAccount = await billingAccountRepository.FirstOrDefaultAsync(
            new BillingAccountByTenantAndIdSpecification(tenantId, billingAccountId),
            cancellationToken);
        var payment = await paymentRepository.FirstOrDefaultAsync(
            new PaymentTransactionByTenantAndIdSpecification(tenantId, paymentTransactionId),
            cancellationToken);
        if (billingAccount is null || payment is null)
        {
            logger.LogWarning(
                "Settlement evidence was rejected because billing account {BillingAccountId} or payment {PaymentTransactionId} was not found for tenant {TenantId}.",
                billingAccountId,
                paymentTransactionId,
                tenantId);
            return null;
        }

        if (payment.PaymentIntent == PaymentIntent.WalletTopUp &&
            !await HasCommittedFullWalletCreditAsync(payment, cancellationToken))
        {
            logger.LogWarning(
                "Settlement evidence for wallet payment {PaymentTransactionId} was deferred because no matching committed full wallet credit exists for tenant {TenantId}.",
                payment.Id,
                tenantId);
            return null;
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
            ?? throw new InvalidOperationException($"Currency '{payment.CurrencyId}' was not found.");

        try
        {
            return VerifiedSettlementEvidence.FromSucceededPayment(
                payment,
                FinancialDocumentCurrency.FromReferenceData(currencyRecord),
                billingAccount,
                purchase,
                renewal);
        }
        catch (AggregateStateException exception)
        {
            logger.LogWarning(
                "Settlement evidence was rejected for billing account {BillingAccountId} and payment {PaymentTransactionId} with status {PaymentStatus}: {Reason}",
                billingAccount.Id,
                payment.Id,
                payment.PaymentStatus,
                exception.Message);
            return null;
        }
    }

    /// <summary>
    /// A wallet top-up is documented only after its credit commits: a WalletFunding credit for this payment, into a
    /// wallet owned by the paying stakeholder in the same tenant, for exactly the requested amount and currency.
    /// </summary>
    private async Task<bool> HasCommittedFullWalletCreditAsync(PaymentTransaction payment, CancellationToken cancellationToken)
    {
        var credit = await walletTransactionRepository.FirstOrDefaultAsync(
            new WalletTransactionByPaymentTransactionSpecification(payment.Id),
            cancellationToken);
        if (credit is null ||
            credit.TransactionType != WalletTransactionType.Credit ||
            credit.TransactionCategory != WalletTransactionCategory.WalletFunding ||
            credit.Amount != payment.Amount ||
            credit.CurrencyId != payment.CurrencyId)
        {
            return false;
        }

        var wallet = await walletRepository.GetByIdAsync(credit.WalletId, cancellationToken);
        return wallet is not null &&
            wallet.TenantId == payment.TenantId &&
            wallet.StakeholderId == payment.StakeholderId &&
            wallet.CurrencyId == payment.CurrencyId;
    }
}
