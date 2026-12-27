using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Reading;

/// <summary>Shared read-model to response mapping for customer and administrative financial document contracts.</summary>
public static class FinancialDocumentResponseMapper
{
    /// <summary>The amount still owed: the total while the invoice awaits payment, otherwise zero.</summary>
    public static decimal AmountDue(InvoiceListItemReadModel invoice) =>
        invoice.Status is InvoiceStatus.Issued or InvoiceStatus.Overdue ? invoice.GrandTotal : 0m;

    /// <summary>Only exact full settlement exists, so a paid invoice was paid its total and nothing else was paid.</summary>
    public static decimal AmountPaid(InvoiceListItemReadModel invoice) =>
        invoice.Status == InvoiceStatus.Paid ? invoice.GrandTotal : 0m;

    public static InvoiceDisplayStatus DisplayStatus(InvoiceListItemReadModel invoice, DateTimeOffset nowUtc) =>
        InvoiceDisplayStatusRules.Resolve(invoice.Status, invoice.DueAtUtc, nowUtc);

    public static InvoicePaymentResponse Payment(InvoiceListItemReadModel invoice, DateTimeOffset nowUtc)
    {
        var availability = InvoicePaymentAvailabilityRules.Resolve(
            invoice.Status,
            invoice.SourceType,
            invoice.Collection,
            nowUtc);
        var collection = invoice.Collection is not null &&
            invoice.Status is InvoiceStatus.Issued or InvoiceStatus.Overdue
                ? new InvoiceAutomaticCollectionResponse(
                    invoice.Collection.RenewalStatus.ToString(),
                    invoice.Collection.NextAttemptAtUtc,
                    invoice.Collection.CollectionDeadlineUtc)
                : null;
        // No supported customer-initiated payment path exists yet, so no availability is payable.
        return new InvoicePaymentResponse(false, availability.ToString(), collection);
    }

    public static FinancialDocumentReferenceResponse? Reference(FinancialDocumentReferenceReadModel? reference) =>
        reference is null ? null : new FinancialDocumentReferenceResponse(reference.Id, reference.Number);

    public static FinancialDocumentSubscriptionResponse? Subscription(FinancialDocumentSubscriptionReadModel? subscription) =>
        subscription is null
            ? null
            : new FinancialDocumentSubscriptionResponse(
                subscription.SubscriptionId,
                subscription.SubscriptionPurchaseId,
                subscription.SubscriptionRenewalId,
                subscription.PlanCode,
                subscription.PlanName,
                subscription.BillingInterval?.ToString(),
                subscription.PeriodStartUtc,
                subscription.PeriodEndUtc);

    public static DocumentPartyResponse? Party(DocumentPartyReadModel? party) =>
        party is null
            ? null
            : new DocumentPartyResponse(
                party.Name,
                party.AddressLine1,
                party.AddressLine2,
                party.City,
                party.Region,
                party.PostalCode,
                party.CountryCode,
                party.Email,
                party.Phone,
                party.TaxIdentifier);

    public static IReadOnlyList<InvoiceLineResponse> Lines(IReadOnlyList<InvoiceLineReadModel> lines) =>
        lines
            .OrderBy(line => line.Sequence)
            .Select(line => new InvoiceLineResponse(
                line.Sequence,
                line.Description,
                line.Quantity,
                line.UnitAmount,
                line.Discount,
                line.Subtotal,
                line.TaxPolicyType.ToString(),
                line.TaxCode,
                line.TaxRate,
                line.TaxAmount,
                line.Total))
            .ToArray();

    public static IReadOnlyList<TaxBreakdownResponse> TaxBreakdown(IReadOnlyList<InvoiceLineReadModel> lines) =>
        lines
            .GroupBy(line => new { line.TaxPolicyType, line.TaxCode, line.TaxRate })
            .OrderBy(group => group.Min(line => line.Sequence))
            .Select(group => new TaxBreakdownResponse(
                group.Key.TaxPolicyType.ToString(),
                group.Key.TaxCode,
                group.Key.TaxRate,
                group.Sum(line => line.Subtotal - line.Discount),
                group.Sum(line => line.TaxAmount)))
            .ToArray();

    public static InvoiceBreakdownResponse? Breakdown(InvoiceBreakdownReadModel? breakdown) =>
        breakdown is null
            ? null
            : new InvoiceBreakdownResponse(
                breakdown.Subtotal,
                breakdown.TotalDiscount,
                breakdown.TaxAmount,
                breakdown.GrandTotal,
                Lines(breakdown.Lines),
                TaxBreakdown(breakdown.Lines));

    public static FinancialDocumentPaymentResponse? CustomerPayment(FinancialDocumentPaymentReadModel? payment) =>
        payment is null
            ? null
            : new FinancialDocumentPaymentResponse(
                payment.ProviderName,
                MethodType(payment),
                payment.MerchantReference,
                payment.CompletedAtUtc);

    public static AdminFinancialDocumentPaymentResponse? AdminPayment(FinancialDocumentPaymentReadModel? payment) =>
        payment is null
            ? null
            : new AdminFinancialDocumentPaymentResponse(
                payment.PaymentTransactionId,
                payment.ProviderName,
                MethodType(payment),
                payment.MerchantReference,
                payment.ProviderReference,
                payment.CompletedAtUtc);

    /// <summary>A payment the provider never accepted has no method type yet.</summary>
    private static string? MethodType(FinancialDocumentPaymentReadModel payment) =>
        Enum.IsDefined(payment.MethodType) ? payment.MethodType.ToString() : null;
}
