using BackendProjectTemplate.Domain.Authentication.Persistence;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using System.Text.Json;

namespace BackendProjectTemplate.Domain.Exports;

public sealed class ExportRequesterValidator(
    IRepository<Stakeholder> stakeholderRepository,
    IAppUserRepository appUserRepository,
    IUserPermissionService permissionService,
    IFinancialDocumentReadModelRepository? financialDocumentRepository = null)
{
    public async Task<ExportRequesterValidationResult> ValidateAsync(
        ExportRequest export,
        Guid? expectedStakeholderId,
        CancellationToken cancellationToken)
    {
        if (expectedStakeholderId is { } expected && expected != export.RequestedByStakeholderId)
        {
            return new(ExportRequesterValidationStatus.RequesterUnavailable, null);
        }

        if (!ExportDefinitions.TryGet(export.ExportType, out var definition))
        {
            return new(ExportRequesterValidationStatus.UnsupportedExportType, null);
        }

        var stakeholder = await stakeholderRepository.GetByIdAsync(export.RequestedByStakeholderId, cancellationToken);
        if (stakeholder is null)
        {
            return new(ExportRequesterValidationStatus.RequesterUnavailable, null);
        }

        if (stakeholder.AppUserId != export.RequestedByUserId)
        {
            return new(ExportRequesterValidationStatus.IdentityChanged, stakeholder);
        }

        var user = await appUserRepository.GetByIdAsync(stakeholder.AppUserId, cancellationToken);
        if (user is null || user.IsDeleted || user.IsAdministrativelyLocked || !user.EmailConfirmed ||
            !string.Equals(user.Email, export.RecipientEmail, StringComparison.OrdinalIgnoreCase))
        {
            return new(ExportRequesterValidationStatus.IdentityChanged, stakeholder);
        }

        return definition.AuthorizationStrategy switch
        {
            ExportAuthorizationStrategy.AdministrativePermission =>
                await ValidateAdministrativePermissionAsync(definition, user.Id, stakeholder, cancellationToken),
            ExportAuthorizationStrategy.FinancialDocument =>
                await ValidateFinancialDocumentAsync(export, definition, user.Id, stakeholder, cancellationToken),
            _ => new(ExportRequesterValidationStatus.UnsupportedExportType, stakeholder)
        };
    }

    private async Task<ExportRequesterValidationResult> ValidateAdministrativePermissionAsync(
        ExportDefinition definition,
        Guid userId,
        Stakeholder stakeholder,
        CancellationToken cancellationToken) =>
        await permissionService.HasPermissionAsync(userId, definition.RequiredPermission, cancellationToken)
            ? new(ExportRequesterValidationStatus.Valid, stakeholder)
            : new(ExportRequesterValidationStatus.AuthorizationRevoked, stakeholder);

    private async Task<ExportRequesterValidationResult> ValidateFinancialDocumentAsync(
        ExportRequest export,
        ExportDefinition definition,
        Guid userId,
        Stakeholder stakeholder,
        CancellationToken cancellationToken)
    {
        if (financialDocumentRepository is null ||
            !TryReadParameters(export, out var documentId, out var documentTenantId, out var accessContext))
        {
            return new(ExportRequesterValidationStatus.InvalidParameters, stakeholder);
        }

        FinancialDocumentAccessScope scope;
        switch (accessContext)
        {
            case FinancialDocumentExportAccessContext.Customer:
                if (export.ActorTenantId is not { } actorTenantId ||
                    actorTenantId != stakeholder.TenantId ||
                    documentTenantId != actorTenantId)
                {
                    return new(ExportRequesterValidationStatus.AuthorizationRevoked, stakeholder);
                }

                scope = FinancialDocumentAccessScope.ForCustomer(actorTenantId, stakeholder.Id);
                break;
            case FinancialDocumentExportAccessContext.Administrative:
                if (!await permissionService.HasPermissionAsync(userId, definition.RequiredPermission, cancellationToken))
                {
                    return new(ExportRequesterValidationStatus.AuthorizationRevoked, stakeholder);
                }

                scope = FinancialDocumentAccessScope.Administrative;
                break;
            default:
                return new(ExportRequesterValidationStatus.InvalidParameters, stakeholder);
        }

        if (export.ExportType == ExportType.InvoicePdf)
        {
            var invoice = await financialDocumentRepository.GetInvoiceAsync(scope, documentId, cancellationToken);
            return invoice is not null &&
                invoice.Summary.TenantId == documentTenantId &&
                invoice.Summary.Status != InvoiceStatus.Draft &&
                invoice.Summary.Number is not null
                    ? new(ExportRequesterValidationStatus.Valid, stakeholder)
                    : new(ExportRequesterValidationStatus.AuthorizationRevoked, stakeholder);
        }

        var receipt = await financialDocumentRepository.GetReceiptAsync(scope, documentId, cancellationToken);
        return receipt is not null && receipt.Summary.TenantId == documentTenantId
            ? new(ExportRequesterValidationStatus.Valid, stakeholder)
            : new(ExportRequesterValidationStatus.AuthorizationRevoked, stakeholder);
    }

    private static bool TryReadParameters(
        ExportRequest export,
        out Guid documentId,
        out Guid documentTenantId,
        out FinancialDocumentExportAccessContext accessContext)
    {
        try
        {
            (documentId, documentTenantId, accessContext) = export.ExportType switch
            {
                ExportType.InvoicePdf => Read(ExportParametersSerializer.Deserialize<InvoicePdfExportParameters>(export.ParametersJson)),
                ExportType.ReceiptPdf => Read(ExportParametersSerializer.Deserialize<ReceiptPdfExportParameters>(export.ParametersJson)),
                _ => default
            };
            return documentId != Guid.Empty && documentTenantId != Guid.Empty &&
                accessContext is FinancialDocumentExportAccessContext.Customer or FinancialDocumentExportAccessContext.Administrative;
        }
        catch (JsonException)
        {
            documentId = default;
            documentTenantId = default;
            accessContext = default;
            return false;
        }
        catch (InvalidOperationException)
        {
            documentId = default;
            documentTenantId = default;
            accessContext = default;
            return false;
        }
    }

    private static (Guid, Guid, FinancialDocumentExportAccessContext) Read(InvoicePdfExportParameters parameters) =>
        (parameters.DocumentId, parameters.DocumentTenantId, parameters.AccessContext);

    private static (Guid, Guid, FinancialDocumentExportAccessContext) Read(ReceiptPdfExportParameters parameters) =>
        (parameters.DocumentId, parameters.DocumentTenantId, parameters.AccessContext);
}
