using BackendProjectTemplate.Contracts.Commands.Exports;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Common.Storage;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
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
        options.Value.Validate();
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
        using var scope = serviceScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var maintenance = services.GetRequiredService<IExportMaintenanceRepository>();
        var exports = services.GetRequiredService<IRepository<ExportRequest>>();
        var stakeholders = services.GetRequiredService<IRepository<Stakeholder>>();
        var storage = services.GetRequiredService<IObjectStorageService>();
        var commandSender = services.GetRequiredService<ICommandSender>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var utcNow = timeProvider.GetUtcNow();

        foreach (var export in await maintenance.ListStaleProcessingAsync(utcNow, BatchSize, cancellationToken))
        {
            var stakeholder = await stakeholders.GetByIdAsync(export.RequestedByStakeholderId, cancellationToken);
            if (stakeholder is null)
            {
                continue;
            }

            export.RecoverStaleProcessing(utcNow);
            exports.Update(export);
            await commandSender.SendAsync(new GenerateExportCommand(export.Id)
            {
                StakeholderId = stakeholder.Id,
                TenantId = stakeholder.TenantId,
                RequestedAt = utcNow
            }, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        foreach (var export in await maintenance.ListExpiredAsync(utcNow, BatchSize, cancellationToken))
        {
            if (export.ObjectKey is not null && export.StorageProviderKey is not null)
            {
                await storage.DeletePrivateObjectAsync(export.ObjectKey, export.StorageProviderKey, cancellationToken);
            }

            export.MarkExpired(utcNow);
            exports.Update(export);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }
}
