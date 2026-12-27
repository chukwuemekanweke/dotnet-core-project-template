using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Subscriptions;

namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>
/// Server-side payment eligibility for an invoice, derived from the persisted invoice and its underlying obligation, never
/// from the invoice status alone. Customer-initiated payment is not offered: a purchase invoice is only ever issued for a
/// payment that already succeeded, and a renewal invoice can only be settled by a payment attached to one of its
/// renewal's attempts, which are merchant-initiated saved-card charges that require a recurring authorization. Starting
/// another kind of payment would either be unreconcilable by the settlement workflow or bypass the renewal retry policy.
/// </summary>
public static class InvoicePaymentAvailabilityRules
{
    public static InvoicePaymentAvailability Resolve(
        InvoiceStatus status,
        FinancialDocumentSourceType sourceType,
        InvoiceCollectionReadModel? collection,
        DateTimeOffset nowUtc)
    {
        switch (status)
        {
            case InvoiceStatus.Draft:
                return InvoicePaymentAvailability.NotIssued;
            case InvoiceStatus.Paid:
                return InvoicePaymentAvailability.Paid;
            case InvoiceStatus.Void:
                return InvoicePaymentAvailability.Void;
            case not (InvoiceStatus.Issued or InvoiceStatus.Overdue):
                return InvoicePaymentAvailability.UnexpectedState;
        }

        return sourceType switch
        {
            // Purchase invoices document an already-collected payment and are settled by it in the same transaction.
            FinancialDocumentSourceType.SubscriptionPurchase => InvoicePaymentAvailability.SettlementPending,
            FinancialDocumentSourceType.SubscriptionRenewal when collection is not null => ResolveRenewal(collection, nowUtc),
            _ => InvoicePaymentAvailability.NotSupported
        };
    }

    private static InvoicePaymentAvailability ResolveRenewal(
        InvoiceCollectionReadModel collection,
        DateTimeOffset nowUtc)
    {
        if (collection.HasSucceededAttempt)
        {
            return InvoicePaymentAvailability.SettlementPending;
        }

        if (collection.HasUnresolvedAttempt)
        {
            return InvoicePaymentAvailability.PaymentInProgress;
        }

        if (collection.CollectionDeadlineUtc.HasValue && collection.CollectionDeadlineUtc.Value <= nowUtc)
        {
            return InvoicePaymentAvailability.CollectionEnded;
        }

        return collection.RenewalStatus switch
        {
            SubscriptionRenewalStatus.Charging or SubscriptionRenewalStatus.AwaitingReconciliation =>
                InvoicePaymentAvailability.PaymentInProgress,
            SubscriptionRenewalStatus.Pending or SubscriptionRenewalStatus.RetryScheduled =>
                InvoicePaymentAvailability.AutomaticCollection,
            SubscriptionRenewalStatus.AwaitingAuthorization => InvoicePaymentAvailability.PaymentMethodRequired,
            SubscriptionRenewalStatus.Fulfilled or SubscriptionRenewalStatus.FulfillmentBlocked =>
                InvoicePaymentAvailability.SettlementPending,
            SubscriptionRenewalStatus.Exhausted or SubscriptionRenewalStatus.Cancelled =>
                InvoicePaymentAvailability.CollectionEnded,
            _ => InvoicePaymentAvailability.UnexpectedState
        };
    }
}
