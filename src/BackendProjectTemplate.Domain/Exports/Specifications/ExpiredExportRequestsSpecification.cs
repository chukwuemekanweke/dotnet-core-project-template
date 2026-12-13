using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports.Entities;

namespace BackendProjectTemplate.Domain.Exports.Specifications;

public sealed class ExpiredExportRequestsSpecification : Specification<ExportRequest>
{
    public ExpiredExportRequestsSpecification(DateTimeOffset utcNow, int batchSize)
    {
        Where(export =>
            export.Status != ExportStatus.Expired &&
            ((export.Status == ExportStatus.Completed && export.ExpiresAtUtc <= utcNow) ||
             (export.Status != ExportStatus.Completed && export.RequestExpiresAtUtc <= utcNow)));
        ApplyOrderBy(export => export.RequestExpiresAtUtc);
        ApplyThenBy(export => export.Id);
        ApplyPaging(0, batchSize);
    }
}
