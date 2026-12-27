using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoiceStatistics;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Features.GetReceipt;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminInvoices;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListAdminReceipts;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListInvoices;
using BackendProjectTemplate.Application.FinancialDocuments.Features.ListReceipts;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminInvoices;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.AdminReceipts;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Invoices;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments.Receipts;
using Microsoft.Extensions.Logging;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.FinancialDocuments;

/// <summary>Real validators and handlers over a substituted read-model repository.</summary>
internal sealed class FinancialDocumentsControllerTestContext
{
    public FinancialDocumentsControllerTestContext()
    {
        CurrentActor.ActorId.Returns(Guid.NewGuid().ToString());
        CurrentActor.TenantId.Returns(Guid.NewGuid());
        CurrentActor.CorrelationId.Returns("correlation");
        CurrentActor.FlowId.Returns("flow");
    }

    public IFinancialDocumentReadModelRepository ReadModels { get; } = Substitute.For<IFinancialDocumentReadModelRepository>();

    public ICurrentActor CurrentActor { get; } = Substitute.For<ICurrentActor>();

    public InvoicesController CreateInvoicesController() =>
        new InvoicesController(
            new ListInvoicesValidator(),
            new ListInvoicesHandler(ReadModels, TimeProvider.System),
            new GetInvoiceHandler(ReadModels, TimeProvider.System, Substitute.For<ILogger<GetInvoiceHandler>>()),
            null!,
            CurrentActor).WithHttpContext();

    public ReceiptsController CreateReceiptsController() =>
        new ReceiptsController(
            new ListReceiptsValidator(),
            new ListReceiptsHandler(ReadModels),
            new GetReceiptHandler(ReadModels, Substitute.For<ILogger<GetReceiptHandler>>()),
            null!,
            CurrentActor).WithHttpContext();

    public AdminInvoicesController CreateAdminInvoicesController() =>
        new AdminInvoicesController(
            new ListAdminInvoicesValidator(),
            new GetAdminInvoiceStatisticsValidator(),
            new ListAdminInvoicesHandler(ReadModels, TimeProvider.System),
            new GetAdminInvoiceHandler(ReadModels, TimeProvider.System),
            new GetAdminInvoiceStatisticsHandler(ReadModels, TimeProvider.System),
            null!).WithHttpContext();

    public AdminReceiptsController CreateAdminReceiptsController() =>
        new AdminReceiptsController(
            new ListAdminReceiptsValidator(),
            new ListAdminReceiptsHandler(ReadModels),
            new GetAdminReceiptHandler(ReadModels),
            null!).WithHttpContext();
}
