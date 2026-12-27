using BackendProjectTemplate.Application.FinancialDocuments.Rendering;
using BackendProjectTemplate.Consumer.Exports;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Payments;
using Shouldly;

namespace BackendProjectTemplate.Consumer.UnitTests.Exports;

public sealed class When_GeneratingFinancialDocumentExports_Should
{
    [Fact]
    public async Task RenderAnIssuedInvoiceIntoTheProvidedStream()
    {
        var tenantId = Guid.CreateVersion7();
        var stakeholderId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var repository = Substitute.For<IFinancialDocumentReadModelRepository>();
        var renderer = Substitute.For<IFinancialDocumentPdfRenderer>();
        var invoice = CreateInvoice(documentId, tenantId);
        repository.GetInvoiceAsync(
                Arg.Is<FinancialDocumentAccessScope>(scope =>
                    scope.CustomerTenantId == tenantId && scope.CustomerStakeholderId == stakeholderId),
                documentId,
                Arg.Any<CancellationToken>())
            .Returns(invoice);
        var generator = new InvoicePdfExportGenerator(repository, renderer, TimeProvider.System);
        var export = CreateExport(
            ExportType.InvoicePdf,
            stakeholderId,
            tenantId,
            ExportParametersSerializer.Serialize(new InvoicePdfExportParameters(
                documentId,
                tenantId,
                FinancialDocumentExportAccessContext.Customer)));
        using var destination = new MemoryStream();

        var result = await generator.GenerateAsync(export, destination, CancellationToken.None);

        result.ShouldBe(new ExportGenerationResult(1, "application/pdf", ".pdf"));
        renderer.Received(1).RenderInvoice(
            invoice,
            Arg.Any<DateTimeOffset>(),
            destination,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RenderAReceiptWithAdministrativeCrossTenantScope()
    {
        var actorTenantId = Guid.CreateVersion7();
        var documentTenantId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var repository = Substitute.For<IFinancialDocumentReadModelRepository>();
        var renderer = Substitute.For<IFinancialDocumentPdfRenderer>();
        var receipt = CreateReceipt(documentId, documentTenantId);
        repository.GetReceiptAsync(
                Arg.Is<FinancialDocumentAccessScope>(scope => scope.IsAdministrative),
                documentId,
                Arg.Any<CancellationToken>())
            .Returns(receipt);
        var generator = new ReceiptPdfExportGenerator(repository, renderer);
        var export = CreateExport(
            ExportType.ReceiptPdf,
            Guid.CreateVersion7(),
            actorTenantId,
            ExportParametersSerializer.Serialize(new ReceiptPdfExportParameters(
                documentId,
                documentTenantId,
                FinancialDocumentExportAccessContext.Administrative)));
        using var destination = new MemoryStream();

        var result = await generator.GenerateAsync(export, destination, CancellationToken.None);

        result.ShouldBe(new ExportGenerationResult(1, "application/pdf", ".pdf"));
        renderer.Received(1).RenderReceipt(receipt, destination, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectAnInvalidPersistedAccessContextPermanently()
    {
        var tenantId = Guid.CreateVersion7();
        var export = CreateExport(
            ExportType.InvoicePdf,
            Guid.CreateVersion7(),
            tenantId,
            ExportParametersSerializer.Serialize(new InvoicePdfExportParameters(
                Guid.CreateVersion7(),
                tenantId,
                (FinancialDocumentExportAccessContext)99)));
        var generator = new InvoicePdfExportGenerator(
            Substitute.For<IFinancialDocumentReadModelRepository>(),
            Substitute.For<IFinancialDocumentPdfRenderer>(),
            TimeProvider.System);

        var exception = await Should.ThrowAsync<ExportGenerationRejectedException>(() =>
            generator.GenerateAsync(export, new MemoryStream(), CancellationToken.None));

        exception.FailureCode.ShouldBe("invalid_access_context");
    }

    private static ExportRequest CreateExport(
        ExportType exportType,
        Guid stakeholderId,
        Guid actorTenantId,
        string parametersJson)
    {
        var now = DateTimeOffset.UtcNow;
        return ExportRequest.Create(
            exportType,
            Guid.CreateVersion7(),
            stakeholderId,
            actorTenantId,
            Guid.CreateVersion7(),
            "requester@example.test",
            parametersJson,
            now,
            now.AddHours(1));
    }

    private static InvoiceDetailReadModel CreateInvoice(Guid id, Guid tenantId)
    {
        var now = DateTimeOffset.UtcNow;
        var summary = new InvoiceListItemReadModel(
            id,
            tenantId,
            Guid.CreateVersion7(),
            BillingAccountOwnerType.Stakeholder,
            "INV-001",
            InvoiceStatus.Issued,
            FinancialDocumentSourceType.SubscriptionPurchase,
            "Subscription",
            "Customer",
            "customer@example.test",
            "NGN",
            2,
            100m,
            0m,
            7.5m,
            107.5m,
            now,
            now.AddDays(7),
            null,
            null,
            null,
            null,
            null);
        return new(summary, null, null, [], "Customer", null, null, null, null, null, null, now, 1);
    }

    private static ReceiptDetailReadModel CreateReceipt(Guid id, Guid tenantId)
    {
        var now = DateTimeOffset.UtcNow;
        var party = new DocumentPartyReadModel("Customer", null, null, null, null, null, "NG", null, null, null);
        var payment = new FinancialDocumentPaymentReadModel(
            Guid.CreateVersion7(),
            "Provider",
            PaymentMethodType.Card,
            "merchant-reference",
            "provider-reference",
            now);
        var summary = new ReceiptListItemReadModel(
            id,
            tenantId,
            Guid.CreateVersion7(),
            BillingAccountOwnerType.Stakeholder,
            "RCT-001",
            ReceiptSource.WalletTopUp,
            "Wallet funding",
            "Customer",
            null,
            "NGN",
            2,
            100m,
            now,
            now,
            payment,
            null,
            null,
            null);
        return new(summary, party, party, "Customer", null, 1);
    }
}
