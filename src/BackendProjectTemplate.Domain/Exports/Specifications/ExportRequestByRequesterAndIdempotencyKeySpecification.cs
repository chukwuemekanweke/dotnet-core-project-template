using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports.Entities;

namespace BackendProjectTemplate.Domain.Exports.Specifications;

public sealed class ExportRequestByRequesterAndIdempotencyKeySpecification : Specification<ExportRequest>
{
    public ExportRequestByRequesterAndIdempotencyKeySpecification(Guid stakeholderId, Guid idempotencyKey)
    {
        Where(export => export.RequestedByStakeholderId == stakeholderId && export.IdempotencyKey == idempotencyKey);
        ApplyPaging(0, 1);
    }
}
