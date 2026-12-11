using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.WebAPI.Features.FinancialDocuments;
using Microsoft.AspNetCore.Http;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.FinancialDocuments;

public sealed class When_GettingFinancialDocument_ThatIsNotAccessible_Should
{
    private readonly FinancialDocumentsControllerTestContext context = new();

    public When_GettingFinancialDocument_ThatIsNotAccessible_Should()
    {
        context.ReadModels.GetInvoiceAsync(Arg.Any<FinancialDocumentAccessScope>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((InvoiceDetailReadModel?)null);
        context.ReadModels.GetReceiptAsync(Arg.Any<FinancialDocumentAccessScope>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((ReceiptDetailReadModel?)null);
    }

    [Fact]
    public async Task ReturnStableNotFoundProblems()
    {
        (await context.CreateInvoicesController().Get(Guid.NewGuid(), CancellationToken.None))
            .Result.ShouldBeProblem(StatusCodes.Status404NotFound, FinancialDocumentErrorCodes.InvoiceNotFound);
        (await context.CreateReceiptsController().Get(Guid.NewGuid(), CancellationToken.None))
            .Result.ShouldBeProblem(StatusCodes.Status404NotFound, FinancialDocumentErrorCodes.ReceiptNotFound);
        (await context.CreateAdminInvoicesController().Get(Guid.NewGuid(), CancellationToken.None))
            .Result.ShouldBeProblem(StatusCodes.Status404NotFound, FinancialDocumentErrorCodes.InvoiceNotFound);
        (await context.CreateAdminReceiptsController().Get(Guid.NewGuid(), CancellationToken.None))
            .Result.ShouldBeProblem(StatusCodes.Status404NotFound, FinancialDocumentErrorCodes.ReceiptNotFound);
    }

    [Fact]
    public async Task ScopeCustomerLookupsToTheAuthenticatedActor()
    {
        var invoiceId = Guid.NewGuid();
        var stakeholderId = Guid.Parse(context.CurrentActor.ActorId);
        var tenantId = context.CurrentActor.TenantId;

        await context.CreateInvoicesController().Get(invoiceId, CancellationToken.None);
        await context.CreateAdminInvoicesController().Get(invoiceId, CancellationToken.None);

        await context.ReadModels.Received(1).GetInvoiceAsync(
            Arg.Is<FinancialDocumentAccessScope>(scope =>
                scope.CustomerStakeholderId == stakeholderId && scope.CustomerTenantId == tenantId),
            invoiceId,
            Arg.Any<CancellationToken>());
        await context.ReadModels.Received(1).GetInvoiceAsync(
            Arg.Is<FinancialDocumentAccessScope>(scope => scope.IsAdministrative),
            invoiceId,
            Arg.Any<CancellationToken>());
    }
}
