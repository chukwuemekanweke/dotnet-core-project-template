using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using Microsoft.EntityFrameworkCore;

namespace BackendProjectTemplate.Infrastructure.Persistence;

public sealed class ExportMaintenanceRepository(AppDbContext dbContext) : IExportMaintenanceRepository
{
    public async Task<IReadOnlyList<ExportRequest>> ListExpiredAsync(DateTimeOffset utcNow, int batchSize, CancellationToken cancellationToken) =>
        await dbContext.ExportRequests
            .Where(export => (export.Status == ExportStatus.Completed || export.Status == ExportStatus.Failed) && export.ExpiresAtUtc <= utcNow)
            .OrderBy(export => export.ExpiresAtUtc).Take(batchSize).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ExportRequest>> ListStaleProcessingAsync(DateTimeOffset utcNow, int batchSize, CancellationToken cancellationToken) =>
        await dbContext.ExportRequests
            .Where(export => export.Status == ExportStatus.Processing && export.ProcessingLeaseExpiresAtUtc <= utcNow)
            .OrderBy(export => export.ProcessingLeaseExpiresAtUtc).Take(batchSize).ToListAsync(cancellationToken);
}
