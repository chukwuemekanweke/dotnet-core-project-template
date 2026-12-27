using BackendProjectTemplate.Application.FinancialDocuments.Rendering;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Consumer.Exports;

public sealed class ReceiptPdfExportGenerator(
    IFinancialDocumentReadModelRepository readModelRepository,
    IFinancialDocumentPdfRenderer renderer) : IExportGenerator
{
    public ExportType ExportType => ExportType.ReceiptPdf;

    public async Task<ExportGenerationResult> GenerateAsync(
        ExportRequest request,
        Stream destination,
        CancellationToken cancellationToken)
    {
        var parameters = Deserialize(request);
        var scope = ResolveScope(request, parameters);
        var receipt = await readModelRepository.GetReceiptAsync(scope, parameters.DocumentId, cancellationToken);
        if (receipt is null || receipt.Summary.TenantId != parameters.DocumentTenantId)
        {
            throw new ExportGenerationRejectedException("document_unavailable");
        }

        renderer.RenderReceipt(receipt, destination, cancellationToken);
        return new ExportGenerationResult(1, "application/pdf", ".pdf");
    }

    private static ReceiptPdfExportParameters Deserialize(ExportRequest request)
    {
        try
        {
            var parameters = ExportParametersSerializer.Deserialize<ReceiptPdfExportParameters>(request.ParametersJson);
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
        ReceiptPdfExportParameters parameters) => parameters.AccessContext switch
        {
            FinancialDocumentExportAccessContext.Customer when
                request.ActorTenantId is { } tenantId && tenantId == parameters.DocumentTenantId =>
                    FinancialDocumentAccessScope.ForCustomer(tenantId, request.RequestedByStakeholderId),
            FinancialDocumentExportAccessContext.Administrative => FinancialDocumentAccessScope.Administrative,
            _ => throw new ExportGenerationRejectedException("invalid_access_context")
        };
}
