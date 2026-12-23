using BackendProjectTemplate.Application.FinancialDocuments.Features.GetInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.FinancialDocuments.Reading;

[Collection(nameof(ContainersCollection))]
public sealed class When_ReadingInvoiceLifecycle_Should(ContainersFixture fixture)
    : FinancialDocumentReadIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReportAnOutstandingRenewalInvoiceAsCollectedAutomatically()
    {
        var renewal = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(renewal.RenewalId);
        var invoiceId = (await InvoicesForRenewalAsync(renewal.RenewalId)).ShouldHaveSingleItem().Id;
        var client = await SignInAsync(StakeholderId);

        var invoice = await GetOkAsync<InvoiceDetailResponse>(client, EndpointUrl.Invoices.DetailV1(invoiceId));

        invoice.Status.ShouldBe("Issued");
        invoice.DisplayStatus.ShouldBe("Issued");
        invoice.IsOverdue.ShouldBeFalse();
        invoice.AmountDue.ShouldBe(PlanPrice);
        invoice.AmountPaid.ShouldBe(0m);
        invoice.Receipt.ShouldBeNull();
        invoice.Settlement.ShouldBeNull();
        invoice.Payment.IsPayable.ShouldBeFalse();
        invoice.Payment.Availability.ShouldBe("AutomaticCollection");
        invoice.Payment.AutomaticCollection.ShouldNotBeNull();
        invoice.Payment.AutomaticCollection.RenewalStatus.ShouldBe("Pending");
        invoice.Subscription!.SubscriptionRenewalId.ShouldBe(renewal.RenewalId);
    }

    [Fact]
    public async Task DeriveOverdueFromTheDueDateWithoutChangingTheInvoice()
    {
        var renewal = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(renewal.RenewalId);
        var invoiceId = (await InvoicesForRenewalAsync(renewal.RenewalId)).ShouldHaveSingleItem().Id;
        await SetDueDateAsync(invoiceId, DateTimeOffset.UtcNow.AddMinutes(-1));
        var client = await SignInAsync(StakeholderId);

        var invoice = await GetOkAsync<InvoiceDetailResponse>(client, EndpointUrl.Invoices.DetailV1(invoiceId));
        invoice.Status.ShouldBe("Issued");
        invoice.DisplayStatus.ShouldBe("Overdue");
        invoice.IsOverdue.ShouldBeTrue();
        invoice.Payment.IsPayable.ShouldBeFalse();
        (await GetOkAsync<ListInvoicesResponse>(client, $"{EndpointUrl.Invoices.V1}?status=Overdue"))
            .Items.ShouldHaveSingleItem().Id.ShouldBe(invoiceId);
        (await GetOkAsync<ListInvoicesResponse>(client, $"{EndpointUrl.Invoices.V1}?status=Issued")).Items.ShouldBeEmpty();
        (await InvoicesForRenewalAsync(renewal.RenewalId)).ShouldHaveSingleItem().Status.ToString().ShouldBe("Issued");
    }

    [Fact]
    public async Task NeverReportAPaidInvoiceOverdue()
    {
        var purchase = await CreatePaidPurchaseAsync(
            StakeholderAccountId, StakeholderId, expiresAtUtc: DateTimeOffset.UtcNow.AddMinutes(-1));
        var client = await SignInAsync(StakeholderId);

        var invoice = await GetOkAsync<InvoiceDetailResponse>(client, EndpointUrl.Invoices.DetailV1(purchase.InvoiceId));

        invoice.DueAtUtc!.Value.ShouldBeLessThan(DateTimeOffset.UtcNow);
        invoice.DisplayStatus.ShouldBe("Paid");
        invoice.IsOverdue.ShouldBeFalse();
        invoice.AmountDue.ShouldBe(0m);
        (await GetOkAsync<ListInvoicesResponse>(client, $"{EndpointUrl.Invoices.V1}?status=Overdue")).Items.ShouldBeEmpty();
        (await GetOkAsync<ListInvoicesResponse>(client, $"{EndpointUrl.Invoices.V1}?status=Paid")).Items.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task ReportAVoidInvoiceAsNeitherDueNorPayable()
    {
        var renewal = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(renewal.RenewalId);
        var invoiceId = (await InvoicesForRenewalAsync(renewal.RenewalId)).ShouldHaveSingleItem().Id;
        await ExecuteAsync(async dbContext =>
        {
            var persistedRenewal = await dbContext.SubscriptionRenewals.SingleAsync(item => item.Id == renewal.RenewalId);
            persistedRenewal.MarkExhausted(DateTimeOffset.UtcNow);
            await dbContext.SaveChangesAsync();
        });
        await VoidInvoiceAsync(invoiceId);
        var client = await SignInAsync(StakeholderId);

        var invoice = await GetOkAsync<InvoiceDetailResponse>(client, EndpointUrl.Invoices.DetailV1(invoiceId));

        invoice.DisplayStatus.ShouldBe("Void");
        invoice.IsOverdue.ShouldBeFalse();
        invoice.AmountDue.ShouldBe(0m);
        invoice.VoidedAtUtc.ShouldNotBeNull();
        invoice.Payment.IsPayable.ShouldBeFalse();
        invoice.Payment.Availability.ShouldBe("Void");
        invoice.Payment.AutomaticCollection.ShouldBeNull();
    }

    [Fact]
    public async Task ReportAnUnresolvedRenewalChargeAsAPaymentInProgress()
    {
        var renewal = await CreateRenewalAsync();
        await IssueRenewalInvoiceAsync(renewal.RenewalId);
        await AddRenewalAttemptAsync(renewal, AttemptOutcome.Unresolved);
        var invoiceId = (await InvoicesForRenewalAsync(renewal.RenewalId)).ShouldHaveSingleItem().Id;
        var client = await SignInAsync(StakeholderId);

        var summary = (await GetOkAsync<ListInvoicesResponse>(client, EndpointUrl.Invoices.V1)).Items.Single(item => item.Id == invoiceId);

        summary.Payment.IsPayable.ShouldBeFalse();
        summary.Payment.Availability.ShouldBe("PaymentInProgress");
    }
}
