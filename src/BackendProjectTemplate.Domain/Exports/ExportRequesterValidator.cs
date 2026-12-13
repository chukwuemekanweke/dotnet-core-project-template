using BackendProjectTemplate.Domain.Authentication.Persistence;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;

namespace BackendProjectTemplate.Domain.Exports;

public sealed class ExportRequesterValidator(
    IRepository<Stakeholder> stakeholderRepository,
    IAppUserRepository appUserRepository,
    IUserPermissionService permissionService)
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

        return await permissionService.HasPermissionAsync(user.Id, definition.RequiredPermission, cancellationToken)
            ? new(ExportRequesterValidationStatus.Valid, stakeholder)
            : new(ExportRequesterValidationStatus.AuthorizationRevoked, stakeholder);
    }
}
