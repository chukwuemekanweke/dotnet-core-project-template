using BackendProjectTemplate.Contracts.Commands.Exports;
using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Authentication.Persistence;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Exports.Exceptions;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Application.Exports;

public sealed class ExportRequestCreator(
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
    public async Task<RequesterResolution> ResolveRequesterAsync(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(currentActor.ActorId, out var stakeholderId))
        {
            return new(RequesterResolutionStatus.Unavailable, null, null, null, default);
        }

        var stakeholder = await stakeholderRepository.GetByIdAsync(stakeholderId, cancellationToken);
        if (stakeholder is null)
        {
            return new(RequesterResolutionStatus.Unavailable, null, null, null, default);
        }

        var user = await appUserRepository.GetByIdAsync(stakeholder.AppUserId, cancellationToken);
        if (user is null || user.IsDeleted || user.IsAdministrativelyLocked)
        {
            return new(RequesterResolutionStatus.Unavailable, stakeholder, null, currentActor.TenantId, default);
        }

        if (!user.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email))
        {
            return new(RequesterResolutionStatus.VerifiedEmailRequired, stakeholder, user, currentActor.TenantId, default);
        }

        return new(
            RequesterResolutionStatus.Available,
            stakeholder,
            user,
            currentActor.TenantId,
            timeProvider.GetUtcNow());
    }

    public async Task<CreationStatus> CreateAndEnqueueAsync(
        ExportType exportType,
        Guid idempotencyKey,
        string parametersJson,
        RequesterResolution requester,
        CancellationToken cancellationToken)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw new ArgumentException("A non-empty idempotency key is required.", nameof(idempotencyKey));
        }

        var stakeholder = requester.Stakeholder
            ?? throw new InvalidOperationException("An available requester is required.");
        var user = requester.User
            ?? throw new InvalidOperationException("An available requester is required.");
        var export = ExportRequest.Create(
            exportType,
            user.Id,
            stakeholder.Id,
            requester.ActorTenantId,
            idempotencyKey,
            user.Email!,
            parametersJson,
            requester.UtcNow,
            requester.UtcNow.AddMinutes(options.Value.RequestExpirationMinutes));

        if (!(await requesterValidator.ValidateAsync(export, stakeholder.Id, cancellationToken)).IsValid)
        {
            return CreationStatus.Forbidden;
        }

        await exportRepository.AddAsync(export, cancellationToken);
        await commandSender.SendAsync(new GenerateExportCommand(export.Id)
        {
            StakeholderId = stakeholder.Id,
            TenantId = stakeholder.TenantId,
            RequestedAt = requester.UtcNow
        }, cancellationToken);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            requester.CreatedExport = export;
            return CreationStatus.Created;
        }
        catch (ExportRequestOperationConflictException)
        {
            unitOfWork.DiscardChanges();
            return CreationStatus.ConcurrentConflict;
        }
    }

    public enum RequesterResolutionStatus
    {
        Available = 1,
        Unavailable = 2,
        VerifiedEmailRequired = 3
    }

    public enum CreationStatus
    {
        Created = 1,
        ConcurrentConflict = 2,
        Forbidden = 3
    }

    public sealed record RequesterResolution(
        RequesterResolutionStatus Status,
        Stakeholder? Stakeholder,
        AppUser? User,
        Guid? ActorTenantId,
        DateTimeOffset UtcNow)
    {
        public ExportRequest? CreatedExport { get; set; }
    }
}
