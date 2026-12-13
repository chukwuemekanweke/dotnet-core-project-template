using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports.Entities;

namespace BackendProjectTemplate.Domain.Exports.Specifications;

public sealed class OrphanedExportStorageAttemptsSpecification : Specification<ExportStorageAttempt>
{
    public OrphanedExportStorageAttemptsSpecification(DateTimeOffset utcNow, int batchSize)
    {
        Where(attempt => attempt.CommittedAtUtc == null && attempt.CleanedAtUtc == null &&
            attempt.CleanupAfterUtc <= utcNow);
        ApplyOrderBy(attempt => attempt.CleanupAfterUtc);
        ApplyThenBy(attempt => attempt.Id);
        ApplyPaging(0, batchSize);
    }
}
