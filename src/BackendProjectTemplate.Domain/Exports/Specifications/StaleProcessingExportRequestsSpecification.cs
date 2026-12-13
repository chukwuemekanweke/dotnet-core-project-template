using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports.Entities;

namespace BackendProjectTemplate.Domain.Exports.Specifications;

public sealed class StaleProcessingExportRequestsSpecification : Specification<ExportRequest>
{
    public StaleProcessingExportRequestsSpecification(DateTimeOffset utcNow, int batchSize)
    {
        Where(export => export.Status == ExportStatus.Processing &&
            export.ProcessingLeaseExpiresAtUtc <= utcNow && export.RequestExpiresAtUtc > utcNow);
        ApplyOrderBy(export => export.ProcessingLeaseExpiresAtUtc!);
        ApplyThenBy(export => export.Id);
        ApplyPaging(0, batchSize);
    }
}
