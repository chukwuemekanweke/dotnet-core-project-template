using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;

namespace BackendProjectTemplate.Application.Exports.Features.GetExport;

public sealed class GetExportHandler(
    ICurrentActor currentActor,
    IRepository<ExportRequest> exportRepository,
    ExportRequesterValidator requesterValidator,
    TimeProvider timeProvider)
{
    public async Task<GetExportResult?> HandleAsync(Guid exportId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(currentActor.ActorId, out var stakeholderId))
        {
            return null;
        }

        var export = await exportRepository.GetByIdAsync(exportId, cancellationToken);
        if (export is null || export.RequestedByStakeholderId != stakeholderId)
        {
            return null;
        }

        var validation = await requesterValidator.ValidateAsync(export, stakeholderId, cancellationToken);
        if (!validation.IsValid)
        {
            return null;
        }

        var status = export.IsExpired(timeProvider.GetUtcNow()) ? ExportStatus.Expired : export.Status;

        return new GetExportResult(
            export.Id,
            export.ExportType,
            status,
            export.FileName,
            export.ContentType,
            export.FileSizeInBytes,
            export.RecordCount,
            export.RequestedAtUtc,
            export.CompletedAtUtc,
            export.ExpiresAtUtc,
            export.FailureCode);
    }
}
