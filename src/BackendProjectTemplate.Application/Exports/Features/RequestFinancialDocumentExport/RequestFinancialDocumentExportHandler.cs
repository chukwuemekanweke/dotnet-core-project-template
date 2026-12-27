using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Exports.Specifications;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.Exports.Features.RequestFinancialDocumentExport;

public sealed class RequestFinancialDocumentExportHandler(
    ExportRequestCreator requestCreator,
    IRepository<ExportRequest> exportRepository,
    ExportRequesterValidator requesterValidator,
    IFinancialDocumentReadModelRepository readModelRepository)
{
    public async Task<RequestFinancialDocumentExportResult> HandleAsync(
        RequestFinancialDocumentExportCommand command,
        CancellationToken cancellationToken)
    {
        if (command.IdempotencyKey == Guid.Empty)
        {
            throw new ArgumentException("A non-empty idempotency key is required.", nameof(command));
        }
        if (command.ExportType is not (ExportType.InvoicePdf or ExportType.ReceiptPdf) ||
            command.AccessContext is not (FinancialDocumentExportAccessContext.Customer or FinancialDocumentExportAccessContext.Administrative))
        {
            return new(RequestFinancialDocumentExportStatus.Forbidden, null, null);
        }

        var requester = await requestCreator.ResolveRequesterAsync(cancellationToken);
        if (requester.Status == ExportRequestCreator.RequesterResolutionStatus.VerifiedEmailRequired)
        {
            return new(RequestFinancialDocumentExportStatus.VerifiedEmailRequired, null, null);
        }
        if (requester.Status != ExportRequestCreator.RequesterResolutionStatus.Available)
        {
            return new(RequestFinancialDocumentExportStatus.RequesterUnavailable, null, null);
        }

        var scope = ResolveScope(command.AccessContext, requester);
        if (scope is null)
        {
            return new(RequestFinancialDocumentExportStatus.Forbidden, null, null);
        }

        var documentTenantId = await ResolveEligibleDocumentTenantAsync(command, scope, cancellationToken);
        if (documentTenantId is null)
        {
            return new(RequestFinancialDocumentExportStatus.NotFound, null, null);
        }

        var stakeholderId = requester.Stakeholder!.Id;
        var existing = await ResolveExistingAsync(
            stakeholderId,
            command,
            documentTenantId.Value,
            cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var parametersJson = command.ExportType == ExportType.InvoicePdf
            ? ExportParametersSerializer.Serialize(new InvoicePdfExportParameters(
                command.DocumentId,
                documentTenantId.Value,
                command.AccessContext))
            : ExportParametersSerializer.Serialize(new ReceiptPdfExportParameters(
                command.DocumentId,
                documentTenantId.Value,
                command.AccessContext));
        var creation = await requestCreator.CreateAndEnqueueAsync(
            command.ExportType,
            command.IdempotencyKey,
            parametersJson,
            requester,
            cancellationToken);
        if (creation == ExportRequestCreator.CreationStatus.Forbidden)
        {
            return new(RequestFinancialDocumentExportStatus.Forbidden, null, null);
        }
        if (creation == ExportRequestCreator.CreationStatus.ConcurrentConflict)
        {
            return await ResolveExistingAsync(
                stakeholderId,
                command,
                documentTenantId.Value,
                cancellationToken)
                ?? throw new InvalidOperationException("The concurrently committed export could not be reloaded.");
        }

        var export = requester.CreatedExport!;
        return new(RequestFinancialDocumentExportStatus.Accepted, export.Id, export.Status);
    }

    private static FinancialDocumentAccessScope? ResolveScope(
        FinancialDocumentExportAccessContext accessContext,
        ExportRequestCreator.RequesterResolution requester) => accessContext switch
        {
            FinancialDocumentExportAccessContext.Customer when
                requester.ActorTenantId is { } tenantId &&
                requester.Stakeholder!.TenantId == tenantId =>
                    FinancialDocumentAccessScope.ForCustomer(tenantId, requester.Stakeholder.Id),
            FinancialDocumentExportAccessContext.Administrative => FinancialDocumentAccessScope.Administrative,
            _ => null
        };

    private async Task<Guid?> ResolveEligibleDocumentTenantAsync(
        RequestFinancialDocumentExportCommand command,
        FinancialDocumentAccessScope scope,
        CancellationToken cancellationToken)
    {
        if (command.ExportType == ExportType.InvoicePdf)
        {
            var invoice = await readModelRepository.GetInvoiceAsync(scope, command.DocumentId, cancellationToken);
            return invoice is not null && invoice.Summary.Status != InvoiceStatus.Draft && invoice.Summary.Number is not null
                ? invoice.Summary.TenantId
                : null;
        }

        var receipt = await readModelRepository.GetReceiptAsync(scope, command.DocumentId, cancellationToken);
        return receipt?.Summary.TenantId;
    }

    private async Task<RequestFinancialDocumentExportResult?> ResolveExistingAsync(
        Guid stakeholderId,
        RequestFinancialDocumentExportCommand command,
        Guid documentTenantId,
        CancellationToken cancellationToken)
    {
        var existing = await exportRepository.FirstOrDefaultAsync(
            new ExportRequestByRequesterAndIdempotencyKeySpecification(stakeholderId, command.IdempotencyKey),
            cancellationToken);
        if (existing is null)
        {
            return null;
        }

        if (existing.ExportType != command.ExportType || !ParametersMatch(existing, command, documentTenantId))
        {
            return new(RequestFinancialDocumentExportStatus.IdempotencyKeyReused, null, null);
        }

        return (await requesterValidator.ValidateAsync(existing, stakeholderId, cancellationToken)).IsValid
            ? new(RequestFinancialDocumentExportStatus.Accepted, existing.Id, existing.Status)
            : new(RequestFinancialDocumentExportStatus.Forbidden, null, null);
    }

    private static bool ParametersMatch(
        ExportRequest existing,
        RequestFinancialDocumentExportCommand command,
        Guid documentTenantId)
    {
        try
        {
            return existing.ExportType switch
            {
                ExportType.InvoicePdf => ExportParametersSerializer.Deserialize<InvoicePdfExportParameters>(existing.ParametersJson) ==
                    new InvoicePdfExportParameters(command.DocumentId, documentTenantId, command.AccessContext),
                ExportType.ReceiptPdf => ExportParametersSerializer.Deserialize<ReceiptPdfExportParameters>(existing.ParametersJson) ==
                    new ReceiptPdfExportParameters(command.DocumentId, documentTenantId, command.AccessContext),
                _ => false
            };
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
