using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Subscriptions;
using Shouldly;
using static BackendProjectTemplate.Application.UnitTests.FinancialDocuments.Reading.ReadingTestData;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.Reading;

public sealed class When_MappingFinancialDocumentResponses_Should
{
    [Theory]
    [InlineData(InvoiceStatus.Issued, 0, 12_500)]
    [InlineData(InvoiceStatus.Overdue, 0, 12_500)]
    [InlineData(InvoiceStatus.Paid, 12_500, 0)]
    [InlineData(InvoiceStatus.Void, 0, 0)]
    [InlineData(InvoiceStatus.Draft, 0, 0)]
    public void DeriveAmountsPaidAndDueFromStatus(InvoiceStatus status, int expectedPaid, int expectedDue)
    {
        var invoice = Invoice(status);

        FinancialDocumentResponseMapper.AmountPaid(invoice).ShouldBe(expectedPaid);
        FinancialDocumentResponseMapper.AmountDue(invoice).ShouldBe(expectedDue);
    }

    [Fact]
    public void NeverMarkAnInvoicePayableButExposeAutomaticCollectionWhileOutstanding()
    {
        var overdue = Invoice(
            InvoiceStatus.Overdue,
            dueAtUtc: Now.AddDays(-1),
            collection: Collection(SubscriptionRenewalStatus.RetryScheduled));

        var payment = FinancialDocumentResponseMapper.Payment(overdue, Now);

        payment.IsPayable.ShouldBeFalse();
        payment.Availability.ShouldBe(nameof(InvoicePaymentAvailability.AutomaticCollection));
        payment.AutomaticCollection.ShouldNotBeNull();
        payment.AutomaticCollection.RenewalStatus.ShouldBe(nameof(SubscriptionRenewalStatus.RetryScheduled));
        payment.AutomaticCollection.NextAttemptAtUtc.ShouldBe(Now.AddDays(1));
        FinancialDocumentResponseMapper.DisplayStatus(overdue, Now).ShouldBe(InvoiceDisplayStatus.Overdue);
    }

    [Fact]
    public void HideAutomaticCollectionOnceTheInvoiceIsClosed()
    {
        var paid = Invoice(InvoiceStatus.Paid, collection: Collection(SubscriptionRenewalStatus.Fulfilled));

        var payment = FinancialDocumentResponseMapper.Payment(paid, Now);

        payment.IsPayable.ShouldBeFalse();
        payment.Availability.ShouldBe(nameof(InvoicePaymentAvailability.Paid));
        payment.AutomaticCollection.ShouldBeNull();
    }

    [Fact]
    public void GroupTaxBreakdownByPolicyCodeAndRateInLineOrder()
    {
        InvoiceLineReadModel[] lines =
        [
            Line(3, 50m, 0m, TaxPolicyType.ExplicitNoTax, "EXEMPT", 0m, 0m),
            Line(1, 100m, 10m, TaxPolicyType.ExplicitRate, "VAT", 0.075m, 6.75m),
            Line(2, 200m, 0m, TaxPolicyType.ExplicitRate, "VAT", 0.075m, 15m)
        ];

        var breakdown = FinancialDocumentResponseMapper.TaxBreakdown(lines);
        var mappedLines = FinancialDocumentResponseMapper.Lines(lines);

        breakdown.Count.ShouldBe(2);
        breakdown[0].TaxCode.ShouldBe("VAT");
        breakdown[0].TaxableAmount.ShouldBe(290m);
        breakdown[0].TaxAmount.ShouldBe(21.75m);
        breakdown[1].TaxCode.ShouldBe("EXEMPT");
        breakdown[1].TaxAmount.ShouldBe(0m);
        mappedLines.Select(line => line.Sequence).ShouldBe([1, 2, 3]);
    }

    [Fact]
    public void ExposeOnlyCustomerSafePaymentFields()
    {
        var payment = new FinancialDocumentPaymentReadModel(
            Guid.NewGuid(),
            "Credo",
            (PaymentMethodType)0,
            "MRC-1",
            "PROVIDER-SECRET-REF",
            Now);

        var customer = FinancialDocumentResponseMapper.CustomerPayment(payment);
        var admin = FinancialDocumentResponseMapper.AdminPayment(payment);

        customer.ShouldNotBeNull();
        customer.MerchantReference.ShouldBe("MRC-1");
        customer.MethodType.ShouldBeNull();
        typeof(FinancialDocumentPaymentResponse).GetProperty("ProviderReference").ShouldBeNull();
        admin.ShouldNotBeNull();
        admin.ProviderReference.ShouldBe("PROVIDER-SECRET-REF");
    }
}
