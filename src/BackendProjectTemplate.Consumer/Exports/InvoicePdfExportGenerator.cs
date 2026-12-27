using BackendProjectTemplate.Application.FinancialDocuments.Rendering;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Consumer.Exports;

public sealed class InvoicePdfExportGenerator(
    IFinancialDocumentReadModelRepository readModelRepository,
    IFinancialDocumentPdfRenderer renderer,
    TimeProvider timeProvider) : IExportGenerator
{
    public ExportType ExportType => ExportType.InvoicePdf;

    public async Task<ExportGenerationResult> GenerateAsync(
        ExportRequest request,
        Stream destination,
        CancellationToken cancellationToken)
    {
        var parameters = Deserialize(request);
        var scope = ResolveScope(request, parameters);
        var invoice = await readModelRepository.GetInvoiceAsync(scope, parameters.DocumentId, cancellationToken);
        if (invoice is null || invoice.Summary.TenantId != parameters.DocumentTenantId ||
            invoice.Summary.Status == InvoiceStatus.Draft || invoice.Summary.Number is null)
        {
            throw new ExportGenerationRejectedException("document_unavailable");
        }

        var evaluationInstantUtc = timeProvider.GetUtcNow();
        renderer.RenderInvoice(invoice, evaluationInstantUtc, destination, cancellationToken);
        return new ExportGenerationResult(1, "application/pdf", ".pdf");
    }

    private static InvoicePdfExportParameters Deserialize(ExportRequest request)
    {
        try
        {
            var parameters = ExportParametersSerializer.Deserialize<InvoicePdfExportParameters>(request.ParametersJson);
            if (parameters.DocumentId == Guid.Empty || parameters.DocumentTenantId == Guid.Empty)
            {
                throw new ExportGenerationRejectedException("invalid_parameters");
            }

            return parameters;
        }
        catch (ExportGenerationRejectedException)
        {
            throw;
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidOperationException)
        {
            throw new ExportGenerationRejectedException("invalid_parameters", exception);
        }
    }

    private static FinancialDocumentAccessScope ResolveScope(
        ExportRequest request,
        InvoicePdfExportParameters parameters) => parameters.AccessContext switch
        {
            FinancialDocumentExportAccessContext.Customer when
                request.ActorTenantId is { } tenantId && tenantId == parameters.DocumentTenantId =>
                    FinancialDocumentAccessScope.ForCustomer(tenantId, request.RequestedByStakeholderId),
            FinancialDocumentExportAccessContext.Administrative => FinancialDocumentAccessScope.Administrative,
            _ => throw new ExportGenerationRejectedException("invalid_access_context")
        };
}
