using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Subscriptions;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.Reading;

internal static class ReadingTestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    public static InvoiceCollectionReadModel Collection(
        SubscriptionRenewalStatus status,
        bool hasUnresolvedAttempt = false,
        bool hasSucceededAttempt = false) =>
        new(status, Now.AddDays(1), Now.AddDays(7), hasUnresolvedAttempt, hasSucceededAttempt);

    public static InvoiceListItemReadModel Invoice(
        InvoiceStatus status = InvoiceStatus.Issued,
        FinancialDocumentSourceType sourceType = FinancialDocumentSourceType.SubscriptionRenewal,
        DateTimeOffset? dueAtUtc = null,
        InvoiceCollectionReadModel? collection = null,
        FinancialDocumentReferenceReadModel? receipt = null) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            BillingAccountOwnerType.Stakeholder,
            status == InvoiceStatus.Draft ? null : "INV-2026-000001",
            status,
            sourceType,
            "Growth plan",
            "Ada Customer",
            "ada@example.com",
            "NGN",
            2,
            12_500m,
            0m,
            0m,
            12_500m,
            Now.AddDays(-10),
            dueAtUtc ?? Now.AddDays(5),
            status == InvoiceStatus.Paid ? Now.AddDays(-9) : null,
            status == InvoiceStatus.Void ? Now.AddDays(-8) : null,
            null,
            collection,
            receipt);

    public static InvoiceLineReadModel Line(
        int sequence,
        decimal subtotal,
        decimal discount,
        TaxPolicyType policy,
        string code,
        decimal rate,
        decimal tax) =>
        new(sequence, $"Line {sequence}", 1m, subtotal, discount, subtotal, policy, code, rate, tax, subtotal - discount + tax);
}
