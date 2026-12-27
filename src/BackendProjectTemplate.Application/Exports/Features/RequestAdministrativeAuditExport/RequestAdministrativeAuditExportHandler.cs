using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Exports.Specifications;

namespace BackendProjectTemplate.Application.Exports.Features.RequestAdministrativeAuditExport;

public sealed class RequestAdministrativeAuditExportHandler(
    ExportRequestCreator requestCreator,
    IRepository<ExportRequest> exportRepository,
    ExportRequesterValidator requesterValidator)
{
    public async Task<RequestAdministrativeAuditExportResult> HandleAsync(
        RequestAdministrativeAuditExportCommand command,
        CancellationToken cancellationToken)
    {
        if (command.IdempotencyKey == Guid.Empty)
        {
            throw new ArgumentException("A non-empty idempotency key is required.", nameof(command));
        }

        var requester = await requestCreator.ResolveRequesterAsync(cancellationToken);
        if (requester.Status == ExportRequestCreator.RequesterResolutionStatus.VerifiedEmailRequired)
        {
            return new(RequestAdministrativeAuditExportStatus.VerifiedEmailRequired, null, null);
        }
        if (requester.Status != ExportRequestCreator.RequesterResolutionStatus.Available)
        {
            return new(RequestAdministrativeAuditExportStatus.RequesterUnavailable, null, null);
        }

        var stakeholderId = requester.Stakeholder!.Id;
        var existingResult = await ResolveExistingAsync(stakeholderId, command, cancellationToken);
        if (existingResult is not null)
        {
            return existingResult;
        }

        var utcNow = requester.UtcNow;
        var parameters = new AdministrativeAuditExportParameters(
            command.Filter.Search,
            command.Filter.Action,
            command.Filter.ActorUserId,
            command.Filter.TargetType,
            command.Filter.TargetId,
            command.Filter.TenantId,
            command.Filter.CorrelationId,
            command.Filter.FromUtc,
            command.Filter.ToUtc,
            utcNow,
            new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"));
        var creation = await requestCreator.CreateAndEnqueueAsync(
            ExportType.AdministrativeAudit,
            command.IdempotencyKey,
            ExportParametersSerializer.Serialize(parameters),
            requester,
            cancellationToken);
        if (creation == ExportRequestCreator.CreationStatus.Forbidden)
        {
            return new(RequestAdministrativeAuditExportStatus.RequesterUnavailable, null, null);
        }
        if (creation == ExportRequestCreator.CreationStatus.ConcurrentConflict)
        {
            return await ResolveExistingAsync(stakeholderId, command, cancellationToken)
                ?? throw new InvalidOperationException("The concurrently committed export could not be reloaded.");
        }

        var export = requester.CreatedExport!;
        return new(RequestAdministrativeAuditExportStatus.Accepted, export.Id, export.Status);
    }

    private async Task<RequestAdministrativeAuditExportResult?> ResolveExistingAsync(
        Guid stakeholderId,
        RequestAdministrativeAuditExportCommand command,
        CancellationToken cancellationToken)
    {
        var existing = await exportRepository.FirstOrDefaultAsync(
            new ExportRequestByRequesterAndIdempotencyKeySpecification(stakeholderId, command.IdempotencyKey),
            cancellationToken);
        if (existing is null)
        {
            return null;
        }

        if (existing.ExportType != ExportType.AdministrativeAudit)
        {
            return new(RequestAdministrativeAuditExportStatus.IdempotencyKeyReused, null, null);
        }

        if (!(await requesterValidator.ValidateAsync(existing, stakeholderId, cancellationToken)).IsValid)
        {
            return new(RequestAdministrativeAuditExportStatus.RequesterUnavailable, null, null);
        }

        var parameters = ExportParametersSerializer.Deserialize<AdministrativeAuditExportParameters>(existing.ParametersJson);
        var existingFilter = new Domain.Auditing.ReadModels.AdministrativeAuditFilter(
            parameters.Search,
            parameters.Action,
            parameters.ActorUserId,
            parameters.TargetType,
            parameters.TargetId,
            parameters.TenantId,
            parameters.CorrelationId,
            parameters.FromUtc,
            parameters.ToUtc);
        return existingFilter == command.Filter
            ? new(RequestAdministrativeAuditExportStatus.Accepted, existing.Id, existing.Status)
            : new(RequestAdministrativeAuditExportStatus.IdempotencyKeyReused, null, null);
    }
}
