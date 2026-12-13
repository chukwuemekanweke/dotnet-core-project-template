using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Common.Storage;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.Exports.Features.CreateExportDownload;

public sealed class CreateExportDownloadHandler(
    ICurrentActor currentActor,
    IRepository<ExportRequest> exportRepository,
    ExportRequesterValidator requesterValidator,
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

        var utcNow = timeProvider.GetUtcNow();
        var validation = await requesterValidator.ValidateAsync(export, stakeholderId, cancellationToken);
        if (!validation.IsValid)
        {
            return new(
                validation.Status == ExportRequesterValidationStatus.IdentityChanged
                    ? CreateExportDownloadStatus.IdentityChanged
                    : CreateExportDownloadStatus.Forbidden,
                null);
        }

        if (export.IsExpired(utcNow))
        {
            return new(CreateExportDownloadStatus.Expired, null);
        }

        if (export.Status != ExportStatus.Completed || export.ObjectKey is null || export.StorageProviderKey is null ||
            export.FileName is null || export.ContentType is null || export.ExpiresAtUtc is null)
        {
            return new(CreateExportDownloadStatus.NotReady, null);
        }

        var configuredOptions = options.Value;
        var signedUrlExpiresAtUtc = new DateTimeOffset(
            Math.Min(
                utcNow.AddMinutes(configuredOptions.PresignedDownloadExpiryMinutes).UtcTicks,
                export.ExpiresAtUtc.Value.UtcTicks),
            TimeSpan.Zero);
        var result = await objectStorageService.CreatePrivatePresignedDownloadAsync(
            new ObjectStoragePresignedDownloadRequest(
                export.ObjectKey,
                export.StorageProviderKey,
                signedUrlExpiresAtUtc,
                export.FileName,
                export.ContentType),
            cancellationToken);
        return new(CreateExportDownloadStatus.Created, result.DownloadUrl);
    }
}
