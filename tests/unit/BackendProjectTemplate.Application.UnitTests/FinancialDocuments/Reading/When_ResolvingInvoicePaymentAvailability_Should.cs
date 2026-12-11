using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Subscriptions;
using Shouldly;
using static BackendProjectTemplate.Application.UnitTests.FinancialDocuments.Reading.ReadingTestData;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.Reading;

public sealed class When_ResolvingInvoicePaymentAvailability_Should
{
    [Theory]
    [InlineData(InvoiceStatus.Draft, InvoicePaymentAvailability.NotIssued)]
    [InlineData(InvoiceStatus.Paid, InvoicePaymentAvailability.Paid)]
    [InlineData(InvoiceStatus.Void, InvoicePaymentAvailability.Void)]
    public void ReportClosedAndDraftInvoicesAsNeverPayable(InvoiceStatus status, InvoicePaymentAvailability expected) =>
        InvoicePaymentAvailabilityRules.Resolve(
                status,
                FinancialDocumentSourceType.SubscriptionRenewal,
                Collection(SubscriptionRenewalStatus.RetryScheduled))
            .ShouldBe(expected);

    [Fact]
    public void ReportPurchaseInvoiceAsAwaitingSettlement() =>
        InvoicePaymentAvailabilityRules.Resolve(InvoiceStatus.Issued, FinancialDocumentSourceType.SubscriptionPurchase, null)
            .ShouldBe(InvoicePaymentAvailability.SettlementPending);

    [Theory]
    [InlineData(SubscriptionRenewalStatus.Pending, InvoicePaymentAvailability.AutomaticCollection)]
    [InlineData(SubscriptionRenewalStatus.RetryScheduled, InvoicePaymentAvailability.AutomaticCollection)]
    [InlineData(SubscriptionRenewalStatus.Charging, InvoicePaymentAvailability.PaymentInProgress)]
    [InlineData(SubscriptionRenewalStatus.AwaitingReconciliation, InvoicePaymentAvailability.PaymentInProgress)]
    [InlineData(SubscriptionRenewalStatus.AwaitingAuthorization, InvoicePaymentAvailability.PaymentMethodRequired)]
    [InlineData(SubscriptionRenewalStatus.Fulfilled, InvoicePaymentAvailability.SettlementPending)]
    [InlineData(SubscriptionRenewalStatus.FulfillmentBlocked, InvoicePaymentAvailability.SettlementPending)]
    [InlineData(SubscriptionRenewalStatus.Exhausted, InvoicePaymentAvailability.CollectionEnded)]
    [InlineData(SubscriptionRenewalStatus.Cancelled, InvoicePaymentAvailability.CollectionEnded)]
    public void DeriveRenewalAvailabilityFromItsObligation(
        SubscriptionRenewalStatus renewalStatus,
        InvoicePaymentAvailability expected)
    {
        InvoicePaymentAvailabilityRules.Resolve(
                InvoiceStatus.Issued,
                FinancialDocumentSourceType.SubscriptionRenewal,
                Collection(renewalStatus))
            .ShouldBe(expected);
        InvoicePaymentAvailabilityRules.Resolve(
                InvoiceStatus.Overdue,
                FinancialDocumentSourceType.SubscriptionRenewal,
                Collection(renewalStatus))
            .ShouldBe(expected);
    }

    [Fact]
    public void PreferAttemptOutcomesOverRenewalStatus()
    {
        InvoicePaymentAvailabilityRules.Resolve(
                InvoiceStatus.Issued,
                FinancialDocumentSourceType.SubscriptionRenewal,
                Collection(SubscriptionRenewalStatus.RetryScheduled, hasUnresolvedAttempt: true))
            .ShouldBe(InvoicePaymentAvailability.PaymentInProgress);
        InvoicePaymentAvailabilityRules.Resolve(
                InvoiceStatus.Issued,
                FinancialDocumentSourceType.SubscriptionRenewal,
                Collection(SubscriptionRenewalStatus.Exhausted, hasUnresolvedAttempt: true, hasSucceededAttempt: true))
            .ShouldBe(InvoicePaymentAvailability.SettlementPending);
    }

    [Theory]
    [InlineData(FinancialDocumentSourceType.SubscriptionRenewal)]
    [InlineData(FinancialDocumentSourceType.PaymentTransaction)]
    [InlineData(FinancialDocumentSourceType.ExternalBusinessOperation)]
    public void ReportUnsupportedWhenNoObligationIsKnown(FinancialDocumentSourceType sourceType) =>
        InvoicePaymentAvailabilityRules.Resolve(InvoiceStatus.Issued, sourceType, null)
            .ShouldBe(InvoicePaymentAvailability.NotSupported);
}
