using BackendProjectTemplate.Contracts.Commands.Exports;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Common.Storage;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Exports.Specifications;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using BackendProjectTemplate.Jobs.Infrastructure.BackgroundServices;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Jobs.Exports;

public sealed class ExportMaintenanceProcessor(
    IServiceScopeFactory serviceScopeFactory,
    IOptions<ExportOptions> options,
    BackgroundServiceReadinessState readinessState,
    TimeProvider timeProvider,
    ILogger<ExportMaintenanceProcessor> logger) : BackgroundService
{
    public const string ServiceName = nameof(ExportMaintenanceProcessor);
    private const int BatchSize = 100;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        readinessState.MarkReady(ServiceName);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.CleanupIntervalMinutes));
        do
        {
            try
            {
                await RunIterationAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Export maintenance iteration failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunIterationAsync(CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow();
        IReadOnlyList<Guid> staleIds;
        IReadOnlyList<Guid> expiredIds;
        IReadOnlyList<Guid> orphanAttemptIds;
        using (var scope = serviceScopeFactory.CreateScope())
        {
            var exports = scope.ServiceProvider.GetRequiredService<IRepository<ExportRequest>>();
            var attempts = scope.ServiceProvider.GetRequiredService<IRepository<ExportStorageAttempt>>();
            staleIds = (await exports.ListAsync(
                new StaleProcessingExportRequestsSpecification(utcNow, BatchSize), cancellationToken))
                .Select(export => export.Id).ToArray();
            expiredIds = (await exports.ListAsync(
                new ExpiredExportRequestsSpecification(utcNow, BatchSize), cancellationToken))
                .Select(export => export.Id).ToArray();
            orphanAttemptIds = (await attempts.ListAsync(
                new OrphanedExportStorageAttemptsSpecification(utcNow, BatchSize), cancellationToken))
                .Select(attempt => attempt.Id).ToArray();
        }

        foreach (var exportId in staleIds)
        {
            await RunIsolatedAsync(
                () => RecoverStaleAsync(exportId, utcNow, cancellationToken),
                "recover stale export",
                exportId,
                cancellationToken);
        }

        foreach (var exportId in expiredIds)
        {
            await RunIsolatedAsync(
                () => ExpireAsync(exportId, utcNow, cancellationToken),
                "expire export",
                exportId,
                cancellationToken);
        }

        foreach (var attemptId in orphanAttemptIds)
        {
            await RunIsolatedAsync(
                () => CleanupOrphanAsync(attemptId, utcNow, cancellationToken),
                "clean up export storage attempt",
                attemptId,
                cancellationToken);
        }
    }

    private async Task RecoverStaleAsync(Guid exportId, DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var exports = services.GetRequiredService<IRepository<ExportRequest>>();
        var stakeholders = services.GetRequiredService<IRepository<Stakeholder>>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var export = await exports.GetByIdAsync(exportId, cancellationToken);
        if (export?.Status != ExportStatus.Processing || export.ProcessingLeaseExpiresAtUtc > utcNow)
        {
            return;
        }

        var stakeholder = await stakeholders.GetByIdAsync(export.RequestedByStakeholderId, cancellationToken);
        if (stakeholder is null)
        {
            export.Fail(export.ProcessingToken!.Value, "requester_unavailable", utcNow);
            exports.Update(export);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return;
        }

        export.RecoverStaleProcessing(utcNow);
        exports.Update(export);
        await services.GetRequiredService<ICommandSender>().SendAsync(new GenerateExportCommand(export.Id)
        {
            StakeholderId = stakeholder.Id,
            TenantId = stakeholder.TenantId,
            RequestedAt = utcNow
        }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task ExpireAsync(Guid exportId, DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var exports = services.GetRequiredService<IRepository<ExportRequest>>();
        var export = await exports.GetByIdAsync(exportId, cancellationToken);
        if (export is null || !export.IsExpired(utcNow) || export.Status == ExportStatus.Expired)
        {
            return;
        }

        if (export.Status == ExportStatus.Completed && export.ObjectKey is not null && export.StorageProviderKey is not null)
        {
            await services.GetRequiredService<IObjectStorageService>().DeletePrivateObjectAsync(
                export.ObjectKey,
                export.StorageProviderKey,
                cancellationToken);
        }

        export.MarkExpired(utcNow);
        exports.Update(export);
        await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
    }

    private async Task CleanupOrphanAsync(Guid attemptId, DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var attempts = services.GetRequiredService<IRepository<ExportStorageAttempt>>();
        var exports = services.GetRequiredService<IRepository<ExportRequest>>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var attempt = await attempts.GetByIdAsync(attemptId, cancellationToken);
        if (attempt is null || attempt.CommittedAtUtc is not null || attempt.CleanedAtUtc is not null ||
            attempt.CleanupAfterUtc > utcNow)
        {
            return;
        }

        var export = await exports.GetByIdAsync(attempt.ExportRequestId, cancellationToken);
        if (export?.Status == ExportStatus.Completed &&
            string.Equals(export.ObjectKey, attempt.ObjectKey, StringComparison.Ordinal) &&
            string.Equals(export.StorageProviderKey, attempt.StorageProviderKey, StringComparison.Ordinal))
        {
            attempt.MarkCommitted(export.CompletedAtUtc ?? utcNow);
            attempts.Update(attempt);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return;
        }

        try
        {
            await services.GetRequiredService<IObjectStorageService>().DeletePrivateObjectAsync(
                attempt.ObjectKey,
                attempt.StorageProviderKey,
                cancellationToken);
            attempt.MarkCleaned(utcNow);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            attempt.RecordCleanupFailure("storage_delete_failed");
            attempts.Update(attempt);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw;
        }

        attempts.Update(attempt);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task RunIsolatedAsync(
        Func<Task> operation,
        string operationName,
        Guid resourceId,
        CancellationToken cancellationToken)
    {
        try
        {
            await operation();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to {OperationName} {ResourceId}.", operationName, resourceId);
        }
    }
}
