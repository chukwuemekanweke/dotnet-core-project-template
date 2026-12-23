using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Specifications;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using SubscriptionAggregate = BackendProjectTemplate.Domain.Subscriptions.Entities.Subscription;

namespace BackendProjectTemplate.Consumer.FinancialDocuments;

/// <summary>
/// Ensures a renewal obligation's invoice exists and is issued, shared by renewal invoice issuance and renewal payment
/// processing. Returns null only for documented exclusions: a non-billable renewal, a renewal created before the
/// collection deadline was persisted, a tenant with issuance disabled, a renewal before the activation boundary, or an
/// obligation that ended (collection closed or extinguished) without payment. Inconsistent renewal records fail.
/// </summary>
public sealed class SubscriptionRenewalInvoiceIssuer(
    IRepository<Invoice> invoiceRepository,
    IRepository<SubscriptionAggregate> subscriptionRepository,
    FinancialDocumentIssuanceContextResolver contextResolver,
    InvoiceDraftIssuer draftIssuer,
    TimeProvider timeProvider)
{
    /// <param name="verifiedPaymentId">
    /// A succeeded payment of this renewal already proven by the caller; the provider can confirm it before the renewal
    /// attempt itself is marked succeeded.
    /// </param>
    public async Task<Invoice?> EnsureIssuedAsync(
        SubscriptionRenewal renewal,
        Guid? verifiedPaymentId,
        CancellationToken cancellationToken)
    {
        if (renewal.ExpectedPrice <= 0 || renewal.CollectionDeadlineUtc is not { } collectionDeadlineUtc)
        {
            return null;
        }

        var settlementPaymentId = renewal.SucceededAttempt?.PaymentTransactionId ?? verifiedPaymentId;
        var endedUnpaid = settlementPaymentId is null &&
            (renewal.IsObligationExtinguished || timeProvider.GetUtcNow() > collectionDeadlineUtc);
        var invoice = await invoiceRepository.FirstOrDefaultAsync(
            new InvoiceBySubscriptionRenewalSpecification(renewal.TenantId, renewal.Id),
            cancellationToken);
        if (invoice is null)
        {
            if (endedUnpaid)
            {
                return null;
            }

            invoice = await CreateDraftAsync(renewal, cancellationToken);
            if (invoice is null)
            {
                return null;
            }
        }

        // An unpaid draft is never issued once the obligation ended; the void workflow retires it.
        if (invoice.Status != InvoiceStatus.Draft || endedUnpaid)
        {
            return invoice;
        }

        return await draftIssuer.IssueAsync(invoice, collectionDeadlineUtc, settlementPaymentId, cancellationToken);
    }

    private async Task<Invoice?> CreateDraftAsync(SubscriptionRenewal renewal, CancellationToken cancellationToken)
    {
        var subscription = await subscriptionRepository.FirstOrDefaultAsync(
            new SubscriptionForFulfillmentSpecification(renewal.SubscriptionId),
            cancellationToken);
        if (subscription is null || subscription.TenantId != renewal.TenantId)
        {
            throw new CannotProcessMessageNonTransientException(
                $"Renewal '{renewal.Id}' for tenant '{renewal.TenantId}' references subscription '{renewal.SubscriptionId}', which was not found in that tenant.");
        }

        var resolution = await contextResolver.ResolveAsync(
            renewal.TenantId,
            renewal.BillingAccountId,
            renewal.PayerStakeholderId,
            renewal.CreatedAtUtc,
            cancellationToken);
        if (resolution.Context is not { } context)
        {
            return null;
        }

        var currency = await draftIssuer.LoadCurrencyAsync(renewal.CurrencyId, cancellationToken);
        var attribution = InvoiceSourceAttribution.ForSubscriptionRenewal(context.BillingAccount, renewal, currency);
        return await draftIssuer.CreateDraftAsync(
            attribution,
            currency,
            context,
            $"Subscription renewal for {renewal.TargetPeriodStartUtc:yyyy-MM-dd} to {renewal.TargetPeriodEndUtc:yyyy-MM-dd}",
            new InvoiceBySubscriptionRenewalSpecification(renewal.TenantId, renewal.Id),
            cancellationToken);
    }
}
