using BackendProjectTemplate.Application.FinancialDocuments.Reading;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminInvoices;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminReceipts;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Invoices;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Receipts;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.FinancialDocuments;

public sealed class When_ListingFinancialDocuments_WithInvalidQuery_Should
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
    private static readonly string AdminInvoiceCursorSortedByTotal = FinancialDocumentCursor.Encode(
        InvoiceSortField.Total,
        FinancialDocumentSortDirection.Ascending,
        new FinancialDocumentListPosition(null, 125.50m, null, Guid.CreateVersion7()));
    private static readonly string AdminReceiptCursorSortedByAmount = FinancialDocumentCursor.Encode(
        ReceiptSortField.Amount,
        FinancialDocumentSortDirection.Ascending,
        new FinancialDocumentListPosition(null, 125.50m, null, Guid.CreateVersion7()));
    private readonly FinancialDocumentsControllerTestContext context = new();

    public static TheoryData<ListInvoicesRequest> InvalidCustomerInvoiceQueries => new()
    {
        new ListInvoicesRequest(Cursor: "not-a-cursor"),
        new ListInvoicesRequest(Cursor: AdminInvoiceCursorSortedByTotal),
        new ListInvoicesRequest(Limit: 0),
        new ListInvoicesRequest(Limit: 101),
        new ListInvoicesRequest(Status: "Draft"),
        new ListInvoicesRequest(Status: "Pending"),
        new ListInvoicesRequest(Status: "2"),
        new ListInvoicesRequest(BillingAccountOwnerType: "Organization"),
        new ListInvoicesRequest(IssuedFromUtc: Now, IssuedToUtc: Now),
        new ListInvoicesRequest(IssuedFromUtc: Now, IssuedToUtc: Now.AddDays(-1))
    };

    public static TheoryData<ListAdminInvoicesRequest> InvalidAdminInvoiceQueries => new()
    {
        new ListAdminInvoicesRequest(Limit: 500),
        new ListAdminInvoicesRequest(Cursor: "not-a-cursor"),
        new ListAdminInvoicesRequest(Cursor: AdminInvoiceCursorSortedByTotal),
        new ListAdminInvoicesRequest(Cursor: AdminInvoiceCursorSortedByTotal, SortBy: "Total"),
        new ListAdminInvoicesRequest(Cursor: AdminReceiptCursorSortedByAmount, SortBy: "Total", SortDirection: "Ascending"),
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

    public static TheoryData<GetAdminInvoiceStatisticsRequest> InvalidAdminInvoiceStatisticsQueries => new()
    {
        new GetAdminInvoiceStatisticsRequest(CurrencyCode: "US"),
        new GetAdminInvoiceStatisticsRequest(CurrencyCode: "N1R"),
        new GetAdminInvoiceStatisticsRequest(IssuedFromUtc: Now, IssuedToUtc: Now),
        new GetAdminInvoiceStatisticsRequest(IssuedFromUtc: Now, IssuedToUtc: Now.AddMinutes(-1))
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

    [Theory]
    [MemberData(nameof(InvalidAdminInvoiceStatisticsQueries))]
    public async Task RejectInvalidAdminInvoiceStatisticsQueries(GetAdminInvoiceStatisticsRequest request)
    {
        (await context.CreateAdminInvoicesController().Summary(request, CancellationToken.None)).Result.ShouldBeValidationProblem();
        await context.ReadModels.DidNotReceiveWithAnyArgs().GetAdminInvoiceStatisticsAsync(default!, default);
    }

    [Fact]
    public async Task RejectInvalidReceiptQueries()
    {
        var customer = context.CreateReceiptsController();
        var admin = context.CreateAdminReceiptsController();

        (await customer.List(new ListReceiptsRequest(Source: "Refund"), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await customer.List(new ListReceiptsRequest(Limit: 101), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await customer.List(new ListReceiptsRequest(IssuedFromUtc: Now, IssuedToUtc: Now), CancellationToken.None))
            .Result.ShouldBeValidationProblem();
        (await admin.List(new ListAdminReceiptsRequest(SortBy: "DueAt"), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await admin.List(new ListAdminReceiptsRequest(CurrencyCode: "US"), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await admin.List(new ListAdminReceiptsRequest(Limit: 0), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await admin.List(new ListAdminReceiptsRequest(Cursor: AdminReceiptCursorSortedByAmount), CancellationToken.None))
            .Result.ShouldBeValidationProblem();
        (await customer.List(new ListReceiptsRequest(Cursor: AdminInvoiceCursorSortedByTotal), CancellationToken.None))
            .Result.ShouldBeValidationProblem();
        await context.ReadModels.DidNotReceiveWithAnyArgs().ListReceiptsAsync(default!, default);
    }
}
