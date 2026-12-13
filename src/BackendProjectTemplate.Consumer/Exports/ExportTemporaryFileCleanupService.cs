using BackendProjectTemplate.Domain.Exports;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.Consumer.Exports;

public sealed class ExportTemporaryFileCleanupService(
    IOptions<ExportOptions> options,
    TimeProvider timeProvider,
    ILogger<ExportTemporaryFileCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await CleanupAsync(stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.CleanupIntervalMinutes));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await CleanupAsync(stoppingToken);
        }
    }

    private Task CleanupAsync(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "backend-project-template", "exports");
        if (!Directory.Exists(directory))
        {
            return Task.CompletedTask;
        }

        var oldestActiveFileUtc = timeProvider.GetUtcNow()
            .AddMinutes(-options.Value.ProcessingLeaseMinutes);
        foreach (var path in Directory.EnumerateFiles(directory, "export-*.tmp", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var file = new FileInfo(path);
                if (file.LastWriteTimeUtc < oldestActiveFileUtc.UtcDateTime)
                {
                    file.Delete();
                }
            }
            catch (IOException exception)
            {
                logger.LogWarning(exception, "Could not remove an abandoned export temporary file.");
            }
            catch (UnauthorizedAccessException exception)
            {
                logger.LogWarning(exception, "Could not access an abandoned export temporary file.");
            }
        }

        return Task.CompletedTask;
    }
}
