using BackendProjectTemplate.Application.FinancialDocuments.Features.ReconcileFinancialDocuments;
using BackendProjectTemplate.Jobs.Infrastructure.BackgroundServices;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Jobs.FinancialDocuments;

public sealed class FinancialDocumentReconciliationProcessor(
    IServiceScopeFactory serviceScopeFactory,
    IOptions<FinancialDocumentReconciliationOptions> options,
    BackgroundServiceReadinessState readinessState,
    ILogger<FinancialDocumentReconciliationProcessor> logger) : BackgroundService
{
    public const string ServiceName = nameof(FinancialDocumentReconciliationProcessor);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        readinessState.MarkReady(ServiceName);
        if (!options.Value.Enabled)
        {
            logger.LogInformation("Financial-document reconciliation is disabled.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = serviceScopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<FinancialDocumentReconciliationService>();
                await service.HandleAsync(
                    options.Value.LookBack,
                    options.Value.SettleDelay,
                    options.Value.BatchSize,
                    stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Financial-document reconciliation iteration failed.");
            }

            await Task.Delay(options.Value.PollInterval, stoppingToken);
        }
    }
}
