using BackendProjectTemplate.Domain.Authentication.Persistence;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Common.Storage;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.Exports.Features.CreateExportDownload;

public sealed class CreateExportDownloadHandler(
    ICurrentActor currentActor,
    IRepository<ExportRequest> exportRepository,
    IRepository<Stakeholder> stakeholderRepository,
    IAppUserRepository appUserRepository,
    IUserPermissionService permissionService,
    IObjectStorageService objectStorageService,
    IOptions<ExportOptions> options,
    TimeProvider timeProvider)
{
    public async Task<CreateExportDownloadResult> HandleAsync(Guid exportId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(currentActor.ActorId, out var stakeholderId))
        {
            return new(CreateExportDownloadStatus.NotFound, null);
        }

        var export = await exportRepository.GetByIdAsync(exportId, cancellationToken);
        if (export is null || export.RequestedByStakeholderId != stakeholderId)
        {
            return new(CreateExportDownloadStatus.NotFound, null);
        }

        if (export.Status != ExportStatus.Completed || export.ObjectKey is null || export.StorageProviderKey is null || export.FileName is null || export.ContentType is null)
        {
            return new(CreateExportDownloadStatus.NotReady, null);
        }

        var utcNow = timeProvider.GetUtcNow();
        if (utcNow >= export.ExpiresAtUtc)
        {
            return new(CreateExportDownloadStatus.Expired, null);
        }

        if (!await permissionService.HasPermissionAsync(export.RequestedByUserId, ApplicationPermissions.Audit.Export, cancellationToken))
        {
            return new(CreateExportDownloadStatus.Forbidden, null);
        }

        var stakeholder = await stakeholderRepository.GetByIdAsync(stakeholderId, cancellationToken);
        var user = await appUserRepository.GetByIdAsync(export.RequestedByUserId, cancellationToken);
        if (stakeholder is null || user is null || user.IsDeleted || user.IsAdministrativelyLocked ||
            !user.EmailConfirmed || !string.Equals(user.Email, export.RecipientEmail, StringComparison.OrdinalIgnoreCase))
        {
            return new(CreateExportDownloadStatus.IdentityChanged, null);
        }

        var configuredOptions = options.Value;
        configuredOptions.Validate();
        var result = await objectStorageService.CreatePrivatePresignedDownloadAsync(
            new ObjectStoragePresignedDownloadRequest(
                export.ObjectKey,
                export.StorageProviderKey,
                utcNow.AddMinutes(configuredOptions.PresignedDownloadExpiryMinutes),
                export.FileName,
                export.ContentType),
            cancellationToken);
        return new(CreateExportDownloadStatus.Created, result.DownloadUrl);
    }
}
