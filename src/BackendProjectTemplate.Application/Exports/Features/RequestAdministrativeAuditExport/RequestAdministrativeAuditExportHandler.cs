using BackendProjectTemplate.Contracts.Commands.Exports;
using BackendProjectTemplate.Domain.Authentication.Persistence;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Exports.Exceptions;
using BackendProjectTemplate.Domain.Exports.Specifications;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.Exports.Features.RequestAdministrativeAuditExport;

public sealed class RequestAdministrativeAuditExportHandler(
    ICurrentActor currentActor,
    IRepository<Stakeholder> stakeholderRepository,
    IAppUserRepository appUserRepository,
    IRepository<ExportRequest> exportRepository,
    ExportRequesterValidator requesterValidator,
    ICommandSender commandSender,
    IUnitOfWork unitOfWork,
    IOptions<ExportOptions> options,
    TimeProvider timeProvider)
{
    public async Task<RequestAdministrativeAuditExportResult> HandleAsync(
        RequestAdministrativeAuditExportCommand command,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(currentActor.ActorId, out var stakeholderId))
        {
            return new(RequestAdministrativeAuditExportStatus.RequesterUnavailable, null, null);
        }

        if (command.IdempotencyKey == Guid.Empty)
        {
            throw new ArgumentException("A non-empty idempotency key is required.", nameof(command));
        }

        var stakeholder = await stakeholderRepository.GetByIdAsync(stakeholderId, cancellationToken);
        if (stakeholder is null)
        {
            return new(RequestAdministrativeAuditExportStatus.RequesterUnavailable, null, null);
        }
        var user = await appUserRepository.GetByIdAsync(stakeholder.AppUserId, cancellationToken);
        if (user is null || user.IsDeleted || user.IsAdministrativelyLocked)
        {
            return new(RequestAdministrativeAuditExportStatus.RequesterUnavailable, null, null);
        }

        if (!user.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email))
        {
            return new(RequestAdministrativeAuditExportStatus.VerifiedEmailRequired, null, null);
        }

        var existingResult = await ResolveExistingAsync(stakeholder.Id, command, cancellationToken);
        if (existingResult is not null)
        {
            return existingResult;
        }

        var configuredOptions = options.Value;
        var utcNow = timeProvider.GetUtcNow();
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
        var export = ExportRequest.Create(
            ExportType.AdministrativeAudit,
            user.Id,
            stakeholder.Id,
            currentActor.TenantId,
            command.IdempotencyKey,
            user.Email,
            ExportParametersSerializer.Serialize(parameters),
            utcNow,
            utcNow.AddMinutes(configuredOptions.RequestExpirationMinutes));
        if (!(await requesterValidator.ValidateAsync(export, stakeholder.Id, cancellationToken)).IsValid)
        {
            return new(RequestAdministrativeAuditExportStatus.RequesterUnavailable, null, null);
        }

        await exportRepository.AddAsync(export, cancellationToken);
        await commandSender.SendAsync(new GenerateExportCommand(export.Id)
        {
            StakeholderId = stakeholder.Id,
            TenantId = stakeholder.TenantId,
            RequestedAt = utcNow
        }, cancellationToken);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ExportRequestOperationConflictException)
        {
            unitOfWork.DiscardChanges();
            return await ResolveExistingAsync(stakeholder.Id, command, cancellationToken)
                ?? throw new InvalidOperationException("The concurrently committed export could not be reloaded.");
        }

        return new RequestAdministrativeAuditExportResult(RequestAdministrativeAuditExportStatus.Accepted, export.Id, export.Status);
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

        var parameters = ExportParametersSerializer.Deserialize<AdministrativeAuditExportParameters>(existing.ParametersJson);
        var existingFilter = new BackendProjectTemplate.Domain.Auditing.ReadModels.AdministrativeAuditFilter(
            parameters.Search, parameters.Action, parameters.ActorUserId, parameters.TargetType,
            parameters.TargetId, parameters.TenantId, parameters.CorrelationId, parameters.FromUtc, parameters.ToUtc);
        return existingFilter == command.Filter
            ? new(RequestAdministrativeAuditExportStatus.Accepted, existing.Id, existing.Status)
            : new(RequestAdministrativeAuditExportStatus.IdempotencyKeyReused, null, null);
    }
}
