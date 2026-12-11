using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminInvoices;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminReceipts;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Invoices;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Receipts;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.FinancialDocuments;

public sealed class When_ListingFinancialDocuments_WithInvalidQuery_Should
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
    private readonly FinancialDocumentsControllerTestContext context = new();

    public static TheoryData<ListInvoicesRequest> InvalidCustomerInvoiceQueries => new()
    {
        new ListInvoicesRequest(Page: 0),
        new ListInvoicesRequest(Page: 10_001),
        new ListInvoicesRequest(PageSize: 0),
        new ListInvoicesRequest(PageSize: 101),
        new ListInvoicesRequest(Status: "Draft"),
        new ListInvoicesRequest(Status: "Pending"),
        new ListInvoicesRequest(Status: "2"),
        new ListInvoicesRequest(BillingAccountOwnerType: "Organization"),
        new ListInvoicesRequest(IssuedFromUtc: Now, IssuedToUtc: Now),
        new ListInvoicesRequest(IssuedFromUtc: Now, IssuedToUtc: Now.AddDays(-1))
    };

    public static TheoryData<ListAdminInvoicesRequest> InvalidAdminInvoiceQueries => new()
    {
        new ListAdminInvoicesRequest(PageSize: 500),
        new ListAdminInvoicesRequest(SortBy: "CustomerName"),
        new ListAdminInvoicesRequest(SortDirection: "Sideways"),
        new ListAdminInvoicesRequest(CurrencyCode: "NAIRA"),
        new ListAdminInvoicesRequest(CurrencyCode: "N1"),
        new ListAdminInvoicesRequest(SourceType: "PaymentTransaction"),
        new ListAdminInvoicesRequest(SourceType: "Refund"),
        new ListAdminInvoicesRequest(Number: new string('1', 51)),
        new ListAdminInvoicesRequest(Customer: new string('a', 201)),
        new ListAdminInvoicesRequest(DueFromUtc: Now, DueToUtc: Now.AddDays(-1)),
        new ListAdminInvoicesRequest(PaidFromUtc: Now, PaidToUtc: Now)
    };

    [Theory]
    [MemberData(nameof(InvalidCustomerInvoiceQueries))]
    public async Task RejectInvalidCustomerInvoiceQueries(ListInvoicesRequest request)
    {
        (await context.CreateInvoicesController().List(request, CancellationToken.None)).Result.ShouldBeValidationProblem();
        await context.ReadModels.DidNotReceiveWithAnyArgs().ListInvoicesAsync(default!, default);
    }

    [Theory]
    [MemberData(nameof(InvalidAdminInvoiceQueries))]
    public async Task RejectInvalidAdminInvoiceQueries(ListAdminInvoicesRequest request)
    {
        (await context.CreateAdminInvoicesController().List(request, CancellationToken.None)).Result.ShouldBeValidationProblem();
        await context.ReadModels.DidNotReceiveWithAnyArgs().ListInvoicesAsync(default!, default);
    }

    [Fact]
    public async Task RejectInvalidReceiptQueries()
    {
        var customer = context.CreateReceiptsController();
        var admin = context.CreateAdminReceiptsController();

        (await customer.List(new ListReceiptsRequest(Source: "Refund"), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await customer.List(new ListReceiptsRequest(PageSize: 101), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await customer.List(new ListReceiptsRequest(IssuedFromUtc: Now, IssuedToUtc: Now), CancellationToken.None))
            .Result.ShouldBeValidationProblem();
        (await admin.List(new ListAdminReceiptsRequest(SortBy: "DueAt"), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await admin.List(new ListAdminReceiptsRequest(CurrencyCode: "US"), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await admin.List(new ListAdminReceiptsRequest(Page: 0), CancellationToken.None)).Result.ShouldBeValidationProblem();
        await context.ReadModels.DidNotReceiveWithAnyArgs().ListReceiptsAsync(default!, default);
    }
}
