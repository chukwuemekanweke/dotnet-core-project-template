using BackendProjectTemplate.Domain.Exports.Entities;

namespace BackendProjectTemplate.Domain.Exports;

public interface IExportMaintenanceRepository
{
    Task<IReadOnlyList<ExportRequest>> ListExpiredAsync(DateTimeOffset utcNow, int batchSize, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExportRequest>> ListStaleProcessingAsync(DateTimeOffset utcNow, int batchSize, CancellationToken cancellationToken);
}
